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
        var read = await Read(Due(listed.Value, live, before), cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var table = await Table(read.Value, cancellationToken).ConfigureAwait(false);
        if (table.IsError)
        {
            return table.Error;
        }

        var outcome = Judge(before, live, read.Value, table.Value, now);
        if (read.Value.Count > 0 || outcome.Over.Count != before.Over.Count)
        {
            var saved = await store.Save(HookBudgetStateJson.Write(new HookBudgetState(now, outcome.Over)), HookBudgetStateJson.Flags(outcome.Over, Skipped(read.Value, table.Value)), cancellationToken).ConfigureAwait(false);
            if (saved.IsError)
            {
                return saved.Error;
            }
        }

        return outcome;
    }

    // The session and hook pairs the wrapper may skip: the hook's setting allows it, and the session holds enough timed calls of it.
    private static Func<string, string, bool> Skipped(IReadOnlyList<HookSessionRead> read, HookBudgetTable table) =>
        (session, hook) => table.Skips(hook) && read.FirstOrDefault(s => string.Equals(s.Session, session, StringComparison.Ordinal)) is { } found && HookBudgetRules.EnoughToSkip(found.Records, hook);

    // The sessions to read: a file written since the last check began, and every session with a budget still over (a changed budget shows at once).
    private static List<string> Due(IReadOnlyList<HookCostFile> listed, HashSet<string> live, HookBudgetState before) =>
    [
        .. listed
            .Where(f => live.Contains(f.Session) && (before.CheckedAt is not { } at || f.Modified >= at - _margin || before.Over.Any(e => string.Equals(e.Session, f.Session, StringComparison.Ordinal))))
            .Select(static f => f.Session),
    ];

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

    private async ValueTask<Result<HookBudgetTable>> Table(IReadOnlyList<HookSessionRead> sessions, CancellationToken cancellationToken)
    {
        string[] variables = [.. sessions.SelectMany(static s => s.Records).Select(static r => r.Hook).Distinct(StringComparer.Ordinal).SelectMany(static hook => HookBudgetKeys.All.Select(key => HookBudgetKeys.Variable(hook, key)).Append(HookBudgetTable.EnforceVariable(hook)))];
        var sources = await store.Sources(variables, cancellationToken).ConfigureAwait(false);
        if (sources.IsError)
        {
            return sources.Error;
        }

        return HookBudgetTable.From(sources.Value);
    }
}
