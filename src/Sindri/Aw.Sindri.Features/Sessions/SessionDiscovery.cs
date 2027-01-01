using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// One pass over the sources (collector spec §4.1): the process table, Claude's records, the hook's state files. A source that fails is a problem row and leaves the
/// others intact; when the process table itself fails or overruns the pass is not good and the caller keeps the previous snapshot.
/// </summary>
internal sealed class SessionDiscovery(IProcessTable processes, IClaudeSessionRecords records, IFleetStates fleet, IAgentCatalog catalog, SessionSettings settings, SessionHosts hosts, TimeProvider time)
{
    private const string JudgeChild = "AW_JUDGE_CHILD";
    private static readonly AgentId _claude = AgentId.From("claude-code");

    /// <summary>False when launcher.json turned the collector off.</summary>
    internal bool IsEnabled() => settings.Enabled;

    /// <summary>The problem rows every snapshot carries: a test override in this run, an invalid launcher.json.</summary>
    internal IReadOnlyList<SessionProblem> StaticProblems()
    {
        var problems = new List<SessionProblem>();
        if (settings.TestOverride)
        {
            problems.Add(SessionProblems.TestOverride);
        }

        if (settings.ConfigProblem is not null)
        {
            problems.Add(SessionProblems.Launcher(settings.Scope));
        }

        return problems;
    }

    /// <summary>Deletes dead sessions' hook files after a good pass (collector spec §5.4).</summary>
    internal int Prune(IReadOnlyCollection<SessionRef> live, DateTimeOffset now) => fleet.Prune(live, now);

    /// <summary>The sources still running from an earlier pass that gave up on them: by name, so a blocked source is reported again and never started a second time.</summary>
    private readonly Dictionary<string, Task> _abandoned = new(StringComparer.Ordinal);

    /// <summary>Each source's late passes in a row, from the first of them; a source's on-time pass removes it (#4649).</summary>
    private readonly Dictionary<string, LateRun> _lateRuns = new(StringComparer.Ordinal);

    /// <summary>What a source last answered, for the passes where it is late or fails (#6542).</summary>
    private readonly LastAnswers _answers = new();

    /// <summary>The reads about many processes that go on past their pass.</summary>
    private readonly BatchReads _batches = new();

    /// <summary>
    /// One pass. The process table gets the whole <paramref name="budget"/> (past it, null: the caller keeps the previous snapshot); every other source gets its own
    /// fifth of it, so one slow source is one problem row and the rest stay live (collector spec §4.1).
    /// </summary>
    internal Discovered? Discover(TimeSpan budget, CancellationToken cancellationToken)
    {
        var problems = new List<SessionProblem>();
        var pass = new SourcePass(_abandoned, _lateRuns, budget, problems, time, cancellationToken) { Answers = _answers };
        var (outcome, table) = pass.Run("processes", pid: null, processes.Read);
        if (outcome == SourceOutcome.TimedOut)
        {
            return null;   // no Settle, no late streak: the collector's overrun row counts these passes and names the kept list's age from the third (#4244, #4735)
        }

        if (table is null)
        {
            return new Discovered([], [SessionProblems.Source("processes")], Good: false);
        }

        if (table.IsError)
        {
            return new Discovered([], [SessionProblems.ProcessTable(table.Error)], Good: false);
        }

        Prune(table.Value);
        _answers.Follow(table.Value);
        return Assemble(table.Value, pass, problems, cancellationToken);
    }

    private Discovered Assemble(IReadOnlyList<ProcessEntry> table, SourcePass pass, List<SessionProblem> problems, CancellationToken shutdown)
    {
        var agents = Agents();
        var claudeRecords = pass.List("claude-records", records.Read);
        var hooks = pass.List("fleet-states", fleet.Read);
        var byPid = table.ToDictionary(static p => p.Pid);
        var live = LiveRecords(claudeRecords, byPid);
        var unknown = new HashSet<(int Pid, long StartTicks)>();
        var found = AgentProcessRules.Find(table, agents, pid => IsJudgeChild(byPid[pid], pass, unknown), live.ContainsKey);
        var unrecorded = found.Where(f => !live.ContainsKey(f.Process.Pid)).ToList();
        var reads = new ProcessReads(pass, processes, _batches);
        reads.Ask(
            [.. unrecorded.Where(f => HookOf(f, hooks)?.Transcript is null).Select(static f => f.Process.Pid)],
            [.. unrecorded.Where(f => HookOf(f, hooks)?.Cwd is null).Select(static f => f.Process.Pid), .. live.Values.Where(r => r.Cwd is null && HookOf(r, hooks)?.Cwd is null).Select(static r => r.Pid)],
            shutdown);
        var candidates = new List<Candidate>();
        if (agents.Find(static a => a.Id.Equals(_claude)) is { } claudeAgent)
        {
            // why: Claude Code writes a record for `claude -p` too, so the judge's calls arrive here. An unread one passes this filter and `unknown` decides it:
            // shown before it is kept, never shown it waits for a pass that can read it.
            var recorded = live.Values.Select(r => FromRecord(r, byPid[r.Pid], claudeAgent, hooks, reads));
            candidates.AddRange(recorded.Where(static c => !c.Environment.ContainsKey(JudgeChild)));
        }

        candidates.AddRange(unrecorded.Select(f => FromProcess(f, hooks, reads)));
        var sources = hosts.ForPass(pass);
        var detected = candidates.Select(c => c with { Host = SessionHosts.Detect(sources, byPid, c) }).ToList();   // read now: Settle counts what this pass read
        var ownLaunches = OwnLaunches();
        pass.Settle();
        LateReads.Mark(problems, detected, pass);
        NameUnopened(claudeRecords, byPid, problems);
        detected = [.. detected.Select(c => WithoutOldState(c, pass.Recalled("claude-records"), pass.Recalled("fleet-states")))];
        var listed = detected.Where(c => SessionScopeRules.Lists(settings.Scope, c.Host, c.Environment, settings.OwnTmuxDirectory, ownLaunches));
        return new Discovered([.. listed], problems, Good: true)
        {
            Unknown = unknown,
            Pidless = [.. hooks.Where(static h => h.AgentPid is null)],
            OldHooks = pass.Recalled("fleet-states"),
        };
    }

    // why: a state that was not read again is not a read one (the idle sweep nudges and ends a session on it). The session's facts stay; its state is what it
    // would be without the source: the other source's, or the transcript estimate.
    private static Candidate WithoutOldState(Candidate candidate, bool oldRecords, bool oldHooks) => candidate with
    {
        Record = oldRecords && candidate.Record is { } record ? record with { Status = null } : candidate.Record,
        Hook = oldHooks ? null : candidate.Hook,
    };

    /// <summary>This home's launch records, read once per pass and only under scope 'own'.</summary>
    private IReadOnlySet<LaunchId> OwnLaunches() => settings.Scope == SessionScope.All ? new HashSet<LaunchId>() : hosts.OwnLaunches();

    /// <summary>A process whose environment can't be read is unknown, never "not a judge child": it is left out of this pass and its previous state is kept.</summary>
    private bool IsJudgeChild(ProcessEntry process, SourcePass pass, HashSet<(int Pid, long StartTicks)> unknown)
    {
        var pid = process.Pid;
        var (outcome, environment) = pass.Run("environment", pid, _ => processes.Environment(pid));
        if (outcome == SourceOutcome.Done && environment is not null)
        {
            return pass.Keep("environment", pid, environment).ContainsKey(JudgeChild);   // kept: the pass reads it again, and that read may be the late one
        }

        pass.Note("environment", outcome == SourceOutcome.Done ? SourceOutcome.Failed : outcome);
        _ = unknown.Add((pid, process.StartTicks));
        return true;   // left out of this pass either way; the service keeps what it showed before
    }

    /// <summary>Completes when every abandoned read has returned (tests).</summary>
    internal Task AbandonedSettled() => Task.WhenAll([.. _abandoned.Values, .. _batches.Tasks]);

    /// <summary>How many abandoned reads are remembered (tests).</summary>
    internal int AbandonedCount => _abandoned.Count;

    /// <summary>Forgets reads that finished and per-pid reads of processes that are gone, so the map follows the table instead of growing with pid churn.</summary>
    private void Prune(IReadOnlyList<ProcessEntry> table)
    {
        var pids = table.Select(static p => p.Pid).ToHashSet();
        foreach (var (key, task) in _abandoned.ToList())
        {
            var colon = key.IndexOf(':', StringComparison.Ordinal);
            var gone = colon > 0 && int.TryParse(key.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && !pids.Contains(pid);
            if (task.IsCompleted || gone)
            {
                _ = _abandoned.Remove(key);
            }
        }
    }

    // why: only a record whose process still runs can hide a session; one a dead session left behind is no problem. The row names the file, so a person can fix it.
    private static void NameUnopened(IReadOnlyList<ClaudeRecord> records, Dictionary<int, ProcessEntry> byPid, List<SessionProblem> problems)
    {
        var files = records.Where(r => r.Unopened is not null && (r.Pid == 0 || byPid.ContainsKey(r.Pid))).Select(static r => r.Unopened ?? string.Empty).ToList();
        if (files.Count > 0 && !problems.Exists(static p => string.Equals(p.Source, "claude-records", StringComparison.Ordinal)))
        {
            problems.Add(SessionProblems.Unopened(files));
        }
    }

    private static Dictionary<int, ClaudeRecord> LiveRecords(IReadOnlyList<ClaudeRecord> records, Dictionary<int, ProcessEntry> byPid)
    {
        var live = new Dictionary<int, ClaudeRecord>();
        foreach (var record in records)
        {
            if (byPid.TryGetValue(record.Pid, out var process) && SessionLiveness.Matches(record.ProcStart, process.StartTicks) && IsSession(record))
            {
                live[record.Pid] = record;
            }
        }

        return live;
    }

    private static bool IsSession(ClaudeRecord record) =>
        string.Equals(record.Kind, "interactive", StringComparison.Ordinal)
        || (string.Equals(record.Entrypoint, "sdk-ts", StringComparison.Ordinal) && record.Cwd?.Contains("/.t3/worktrees", StringComparison.Ordinal) == true);

    private List<AgentEntry> Agents() =>
        [.. catalog.All.Where(a => settings.Providers is null || settings.Providers.Any(p => p.Equals(a.Id)))];

    private static FleetStateFile? HookOf(ClaudeRecord record, IReadOnlyList<FleetStateFile> hooks) =>
        record.Session is { } id ? hooks.FirstOrDefault(h => h.Provider.Equals(_claude) && h.Session.Equals(id)) : null;

    private static FleetStateFile? HookOf(AgentProcess found, IReadOnlyList<FleetStateFile> hooks) =>
        SessionLiveness.Current(hooks.Where(h => h.Provider.Equals(found.Agent.Id)), found.Process);

    private static Candidate FromRecord(ClaudeRecord record, ProcessEntry process, AgentEntry agent, IReadOnlyList<FleetStateFile> hooks, ProcessReads reads)
    {
        var id = record.Session ?? SessionId.OfProcess(process.Pid, process.StartTicks);
        var hook = HookOf(record, hooks);
        return new Candidate(process, agent, id, IdKnown: record.Session is not null, reads.Environment(process.Pid))
        {
            Record = record,
            Hook = hook,
            Cwd = record.Cwd ?? hook?.Cwd ?? reads.Cwd(process.Pid),
            TranscriptHint = hook?.Transcript,
        };
    }

    private static Candidate FromProcess(AgentProcess found, IReadOnlyList<FleetStateFile> hooks, ProcessReads reads)
    {
        var process = found.Process;
        var hook = HookOf(found, hooks);
        // why: they give the id and the transcript, and a hook that names the transcript gives both
        var files = hook?.Transcript is null ? reads.OpenFiles(process.Pid) : [];
        var known = hook?.Session ?? RolloutId(found.Agent, files);
        return new Candidate(process, found.Agent, known ?? SessionId.OfProcess(process.Pid, process.StartTicks), IdKnown: known is not null, reads.Environment(process.Pid))
        {
            Hook = hook,
            Cwd = hook?.Cwd ?? reads.Cwd(process.Pid),
            TranscriptHint = hook?.Transcript ?? files.FirstOrDefault(static f => f.EndsWith(".jsonl", StringComparison.Ordinal)),
        };
    }

    private static SessionId? RolloutId(AgentEntry agent, IReadOnlyList<string> files)
    {
        if (agent.IdCapture is not { } pattern)
        {
            return null;
        }

        var regex = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        foreach (var file in files)
        {
            var match = regex.Match(file);
            if (match.Success && match.Groups.Count > 1 && SessionId.TryFrom(match.Groups[1].Value, out var id))
            {
                return id;
            }
        }

        return null;
    }
}
