using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.HookCosts;

/// <summary>
/// Judges each session's hook cost records against the budgets, off every hook's path: it runs when `aw-meta hook-costs` or
/// `aw-meta health` runs. It reads the sessions whose file changed since the last check and those with a budget still over,
/// keeps the result in state.json, writes one over flag per session and hook (never for a hook that must always run), and
/// returns one notice per budget that went over or came back. Nothing here skips or stops a hook: a flag whose first line is
/// "enforce skip" (an advisory hook the owner set to skip, over a budget other than the watchdog kill one) is what the hooks' wrapper reads to skip the hook's later calls.
/// </summary>
/// <param name="files">The session files.</param>
/// <param name="store">The budgets, the kept state and the flags.</param>
/// <param name="clock">Dates the check.</param>
public sealed class HookBudgetCheck(IHookCostFiles files, IHookBudgetStore store, TimeProvider clock)
{
    // A file written in the same moment the last check began is read again.
    private static readonly TimeSpan _margin = TimeSpan.FromSeconds(2);

    /// <summary>Runs one check.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What is over now and what changed, or an error when the files can't be listed or the state can't be kept.</returns>
    public async ValueTask<Result<HookBudgetOutcome>> Run(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var listed = await files.List(cancellationToken).ConfigureAwait(false);
        var kept = await store.State(cancellationToken).ConfigureAwait(false);
        if (listed.IsError || kept.IsError)
        {
            return listed.IsError ? listed.Error : kept.Error;
        }

        var before = HookBudgetStateJson.Read(kept.Value);
        HashSet<string> live = [.. listed.Value.Select(static f => f.Session).Where(static s => !string.Equals(s, HookCostSession.NoSession, StringComparison.Ordinal))];
        var known = before.Sessions.Where(m => live.Contains(m.Session)).ToList();

        var read = await ReadDue(listed.Value, live, before, known, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var hooks = known.SelectMany(static m => m.Hooks).Concat(read.Value.SelectMany(static s => s.Records.Select(static r => r.Hook))).Distinct(StringComparer.Ordinal).ToList();
        var sources = await store.Sources(Variables(hooks), cancellationToken).ConfigureAwait(false);
        if (sources.IsError)
        {
            return sources.Error;
        }

        var table = HookBudgetTable.From(sources.Value);
        var outcome = Judge(before, live, read.Value, table, now);
        var (over, losers) = Collide(outcome.Over, before.Over);
        outcome = new HookBudgetOutcome(over, Lost(Told(outcome.Notices, losers), before.Over, over));
        if (read.Value.Count > 0 || outcome.Over.Count != before.Over.Count)
        {
            var saved = await Keep(now, outcome, (losers, before, listed.Value, read.Value, sources.Value), cancellationToken).ConfigureAwait(false);
            if (saved.IsError)
            {
                return saved.Error;
            }
        }

        return outcome;
    }

    // A session that is over is read again only when its file looks different from the one it was judged from, or a budget setting
    // of a hook in those sessions changed: the result is the one a full read gives.
    private async ValueTask<Result<IReadOnlyList<HookSessionRead>>> ReadDue(IReadOnlyList<HookCostFile> listed, HashSet<string> live, HookBudgetState before, List<HookSessionMark> known, CancellationToken cancellationToken)
    {
        var unchanged = before.Over.Count == 0 || (before.Budgets is { } fingerprint && string.Equals(fingerprint, await Fingerprint(known.SelectMany(static m => m.Hooks), cancellationToken).ConfigureAwait(false), StringComparison.Ordinal));
        return await Read(Due(listed, live, before, unchanged), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Keep(DateTimeOffset now, HookBudgetOutcome outcome, (Dictionary<(string Session, string Hook), (string Session, string Hook)> Losers, HookBudgetState Before, IReadOnlyList<HookCostFile> Listed, IReadOnlyList<HookSessionRead> Read, HookBudgetSources Sources) judged, CancellationToken cancellationToken)
    {
        var marks = Marks(outcome.Over, judged.Losers, judged.Before, judged.Listed, judged.Read);
        var state = new HookBudgetState(now, outcome.Over) { Sessions = marks, Budgets = marks.Count > 0 ? Fingerprint(judged.Sources, marks.SelectMany(static m => m.Hooks)) : null };
        return await store.Save(HookBudgetStateJson.Write(state), HookBudgetStateJson.Flags(outcome.Over), cancellationToken).ConfigureAwait(false);
    }

    // The sessions to read: a file written since the last check began, and a session with a budget over whose file or budgets changed (a changed budget shows at once).
    private static List<string> Due(IReadOnlyList<HookCostFile> listed, HashSet<string> live, HookBudgetState before, bool unchanged) =>
    [
        .. listed
            .Where(f => live.Contains(f.Session) && (before.CheckedAt is not { } at || f.Modified >= at - _margin || (before.Over.Any(e => string.Equals(e.Session, f.Session, StringComparison.Ordinal)) && (!unchanged || !Same(before.Sessions, f)))))
            .Select(static f => f.Session),
    ];

    private static bool Same(IReadOnlyList<HookSessionMark> marks, HookCostFile file) =>
        marks.FirstOrDefault(m => string.Equals(m.Session, file.Session, StringComparison.Ordinal)) is { } mark && mark.Size == file.Size && mark.Modified == file.Modified;

    // A session that was not read keeps its entries; one whose file is gone (the 14-day sweep) loses them without a notice.
    private static HookBudgetOutcome Judge(HookBudgetState before, HashSet<string> live, IReadOnlyList<HookSessionRead> read, HookBudgetTable table, DateTimeOffset now)
    {
        HashSet<string> judged = [.. read.Select(static s => s.Session)];
        List<HookOverEntry> over = [.. before.Over.Where(e => live.Contains(e.Session) && !judged.Contains(e.Session))];
        var notices = new List<HookBudgetNotice>();
        foreach (var session in read)
        {
            var (entries, told) = HookBudgetRules.Judge(session, [.. before.Over.Where(e => string.Equals(e.Session, session.Session, StringComparison.Ordinal))], table, now);
            over.AddRange(entries);
            notices.AddRange(told);
        }

        return new HookBudgetOutcome(over, notices);
    }

    // Two flags can name one file (session "a" with hook "b.c", session "a.b" with hook "c"): the one that held it keeps it (else the first by session and hook),
    // the other has no flag, and its entries say so (Flag false, not skipped), in the state as on disk.
    private static (List<HookOverEntry> Over, Dictionary<(string Session, string Hook), (string Session, string Hook)> Losers) Collide(IReadOnlyList<HookOverEntry> over, IReadOnlyList<HookOverEntry> before)
    {
        var owners = new Dictionary<string, (string Session, string Hook)>(StringComparer.Ordinal);
        var losers = new Dictionary<(string Session, string Hook), (string Session, string Hook)>();
        HashSet<(string Session, string Hook)> held = [.. before.Where(static e => e.Flag).Select(static e => (e.Session, e.Hook))];
        var ordered = over.Where(static e => e.Flag).Select(static e => (e.Session, e.Hook)).Distinct().OrderBy(static k => k.Session, StringComparer.Ordinal).ThenBy(static k => k.Hook, StringComparer.Ordinal).ToList();
        // A hook that held its file name keeps it while it stays over; the rest are given a name in order, when it has no owner.
        foreach (var key in ordered.Where(held.Contains).Concat(ordered.Where(k => !held.Contains(k))))
        {
            if (!owners.TryAdd($"{key.Session}.{key.Hook}", key))
            {
                losers[key] = owners[$"{key.Session}.{key.Hook}"];
            }
        }

        return ([.. over.Select(e => losers.ContainsKey((e.Session, e.Hook)) && e.Flag ? e with { Flag = false, Skipped = false, FlagHeldBy = Holder(losers[(e.Session, e.Hook)]) } : e)], losers);
    }

    private static string Holder((string Session, string Hook) owner) => $"hook {owner.Hook} of session {owner.Session}";

    // A hook that had a flag file and has none now, with no other notice for it in this check, gets one: because another hook took
    // the name, or because it must always run now.
    private static List<HookBudgetNotice> Lost(List<HookBudgetNotice> notices, IReadOnlyList<HookOverEntry> before, IReadOnlyList<HookOverEntry> over)
    {
        var told = new List<HookBudgetNotice>(notices);
        foreach (var group in over.GroupBy(static e => (e.Session, e.Hook)))
        {
            var (session, hook) = group.Key;
            if (group.Any(static e => e.Flag) || !before.Any(e => e.Flag && string.Equals(e.Session, session, StringComparison.Ordinal) && string.Equals(e.Hook, hook, StringComparison.Ordinal))
                || notices.Exists(n => n.Over && string.Equals(n.Session, session, StringComparison.Ordinal) && string.Equals(n.Hook, hook, StringComparison.Ordinal)))
            {
                continue;
            }

            var first = group.First();
            var why = first.FlagHeldBy is { } holder ? $"the name {session}.{hook} is now held by {holder}" : "the hook must always run";
            told.Add(new HookBudgetNotice(session, hook, first.Key, Over: true, first.Value, first.Limit, $"hook {hook} in session {session} no longer gets a flag file: {why}"));
        }

        return told;
    }

    private static List<HookBudgetNotice> Told(IReadOnlyList<HookBudgetNotice> notices, Dictionary<(string Session, string Hook), (string Session, string Hook)> losers) =>
    [
        .. notices.Select(n => n.Over && losers.TryGetValue((n.Session, n.Hook), out var owner)
            ? n with { Text = $"{n.Text}. It gets no flag file: the name {n.Session}.{n.Hook} is taken by hook {owner.Hook} of session {owner.Session}" }
            : n),
    ];

    // The file each session that is over was judged from. A session with no flag for a taken name has no mark: it is read again
    // at the next check, so it gets its flag when the name is free.
    private static List<HookSessionMark> Marks(IReadOnlyList<HookOverEntry> over, Dictionary<(string Session, string Hook), (string Session, string Hook)> losers, HookBudgetState before, IReadOnlyList<HookCostFile> listed, IReadOnlyList<HookSessionRead> read)
    {
        var marks = new List<HookSessionMark>();
        foreach (var session in over.GroupBy(static e => e.Session, StringComparer.Ordinal))
        {
            var justRead = read.FirstOrDefault(s => string.Equals(s.Session, session.Key, StringComparison.Ordinal));
            var file = listed.FirstOrDefault(f => string.Equals(f.Session, session.Key, StringComparison.Ordinal));
            if (session.Any(e => losers.ContainsKey((e.Session, e.Hook))))
            {
                continue;
            }

            if (justRead is not null && file is not null)
            {
                marks.Add(new HookSessionMark(session.Key, file.Size, file.Modified, [.. justRead.Records.Select(static r => r.Hook).Distinct(StringComparer.Ordinal)]));
            }
            else if (before.Sessions.FirstOrDefault(m => string.Equals(m.Session, session.Key, StringComparison.Ordinal)) is { } kept)
            {
                marks.Add(kept);
            }
        }

        return marks;
    }

    private static string[] Variables(IEnumerable<string> hooks) =>
        [.. hooks.Distinct(StringComparer.Ordinal).SelectMany(static hook => HookBudgetKeys.All.Select(key => HookBudgetKeys.Variable(hook, key)).Append(HookBudgetTable.EnforceVariable(hook)))];

    private async ValueTask<string> Fingerprint(IEnumerable<string> hooks, CancellationToken cancellationToken)
    {
        var hookList = hooks.ToList();
        var sources = await store.Sources(Variables(hookList), cancellationToken).ConfigureAwait(false);
        return sources.IsError ? string.Empty : Fingerprint(sources.Value, hookList);
    }

    // What decides every budget and setting of these hooks: their variables that are set, the box file and the defaults.
    private static string Fingerprint(HookBudgetSources sources, IEnumerable<string> hooks)
    {
        HashSet<string> names = [.. Variables(hooks)];
        var text = new StringBuilder();
        foreach (var (name, value) in sources.Overrides.Where(o => names.Contains(o.Key)).OrderBy(static o => o.Key, StringComparer.Ordinal))
        {
            _ = text.Append(name).Append('=').Append(value).Append('\n');
        }

        _ = text.Append('\0').Append(sources.Box).Append('\0').Append(sources.Defaults);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private async ValueTask<Result<IReadOnlyList<HookSessionRead>>> Read(List<string> sessions, CancellationToken cancellationToken)
    {
        var read = new List<HookSessionRead>();
        foreach (var session in sessions)
        {
            var text = await files.Read(session, cancellationToken).ConfigureAwait(false);
            if (text.IsError)
            {
                return text.Error;
            }

            if (text.Value is { } lines)
            {
                read.Add(new HookSessionRead(session, HookCostLines.Parse(lines).Records));
            }
        }

        return Results.Success<IReadOnlyList<HookSessionRead>>(read);
    }
}
