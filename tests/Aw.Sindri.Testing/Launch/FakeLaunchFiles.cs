using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Testing.Launch;

/// <summary>An <see cref="ILaunchFiles"/> in memory: a launch is open from <see cref="Open"/> until <see cref="Forget"/>, and the test reads what was forgotten.</summary>
public sealed class FakeLaunchFiles : ILaunchFiles
{
    /// <summary>The proof the request builders carry by default.</summary>
    public const string DefaultProof = "launch-proof-for-tests";

    private readonly Dictionary<LaunchId, string> _open = [];

    private readonly Dictionary<LaunchId, string> _retired = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _turns = [];
    private readonly HashSet<LaunchId> _hadTurn = [];
    private readonly HashSet<LaunchId> _quotaRefused = [];
    private readonly HashSet<LaunchId> _quotaPaused = [];
    private readonly HashSet<LaunchId> _awaited = [];
    private readonly HashSet<LaunchId> _started = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _failed = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _nudged = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _reminded = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _prompts = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _ownerPrompts = [];
    private readonly HashSet<LaunchId> _tools = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _toolSince = [];
    private readonly HashSet<LaunchId> _background = [];
    private readonly HashSet<LaunchId> _held = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _since = [];
    private readonly Dictionary<LaunchId, long> _noted = [];
    private readonly HashSet<LaunchId> _waiting = [];
    private readonly Dictionary<LaunchId, LaunchLockWait> _lockWaits = [];
    private readonly List<LaunchId> _forgotten = [];
    private readonly List<LaunchId> _swept = [];
    private readonly HashSet<LaunchId> _homes = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _limited = [];
    private readonly HashSet<LaunchId> _switches = [];
    private readonly Dictionary<LaunchId, SwitchPick?> _picks = [];
    private Tuple<DateTimeOffset, Action>? _afterTurnRead;

    /// <summary>The lines Sindri said it types by itself, in order.</summary>
    public IList<(LaunchId Launch, string Line)> SindriLines { get; } = [];

    /// <inheritdoc/>
    public void SindriTypes(LaunchId launch, string line) => SindriLines.Add((launch, line));

    /// <summary>The texts said to be typed next and their briefs, in order.</summary>
    public IList<(LaunchId Launch, string Prompt, string? Context)> Briefs { get; } = [];

    /// <summary>Runs at each such call.</summary>
    public Action? OnBrief { get; set; }

    /// <inheritdoc/>
    public bool Brief(LaunchId launch, string prompt, string? context)
    {
        OnBrief?.Invoke();
        Briefs.Add((launch, prompt, context));
        return context is not null && !BriefFails;
    }

    /// <summary>When true, no brief can be written.</summary>
    public bool BriefFails { get; set; }

    /// <summary>The launches whose hook has not taken the last brief.</summary>
    public ISet<LaunchId> BriefsWaiting { get; } = new HashSet<LaunchId>();

    /// <inheritdoc/>
    public bool BriefWaits(LaunchId launch) => BriefsWaiting.Contains(launch);

    /// <summary>The launches whose session reports the end of a turn.</summary>
    public ISet<LaunchId> Reporting { get; } = new HashSet<LaunchId>();

    /// <inheritdoc/>
    public bool ReportsTurnEnds(LaunchId launch) => Reporting.Contains(launch);

    /// <summary>Says <paramref name="launch"/>'s agent has started (its session-start hook ran).</summary>
    /// <param name="launch">The launch.</param>
    public void Start(LaunchId launch) => _ = _started.Add(launch);

    /// <summary>Says Sindri gave <paramref name="launch"/>'s agent a session-start hook, which has not run yet.</summary>
    /// <param name="launch">The launch.</param>
    public void Await(LaunchId launch) => _ = _awaited.Add(launch);

    /// <inheritdoc/>
    public bool Started(LaunchId launch) =>
        !_awaited.Contains(launch) || _started.Contains(launch) || _hadTurn.Contains(launch) || _turns.ContainsKey(launch) || _failed.ContainsKey(launch) || _prompts.ContainsKey(launch) || _tools.Contains(launch) || _background.Contains(launch);

    /// <summary>The lock waits, by launch.</summary>
    public IDictionary<LaunchId, LaunchLockWait> LockWaits => _lockWaits;

    /// <inheritdoc/>
    public LaunchLockWait? LockWait(LaunchId launch) => _lockWaits.GetValueOrDefault(launch);

    /// <summary>The launches whose files were deleted, in order.</summary>
    public IReadOnlyList<LaunchId> Forgotten => _forgotten;

    /// <summary>The launches the start-up sweep removed.</summary>
    public IReadOnlyList<LaunchId> Swept => _swept;

    /// <summary>Makes <paramref name="launch"/> open with <paramref name="proof"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="proof">The proof it accepts.</param>
    public void Open(LaunchId launch, string proof = DefaultProof) => _open[launch] = proof;

    /// <inheritdoc/>
    public bool IsOpen(LaunchId launch) => _open.ContainsKey(launch);

    /// <summary>Gives the launch a session home and nothing else (no capture rule or id file), as a live Seatbelt launch has before its first report.</summary>
    /// <param name="launch">The launch.</param>
    public void OpenSessionHome(LaunchId launch) => _homes.Add(launch);

    /// <inheritdoc/>
    public bool HadTurn(LaunchId launch) => _hadTurn.Contains(launch) || _turns.ContainsKey(launch) || _failed.ContainsKey(launch);

    /// <summary>Says <paramref name="launch"/>'s turn ended at <paramref name="at"/> (the Stop hook touched its file).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    public void EndTurn(LaunchId launch, DateTimeOffset at) => _turns[launch] = at;

    /// <summary>Says an API error ended <paramref name="launch"/>'s turn at <paramref name="at"/> (the StopFailure hook touched its file).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    public void FailTurn(LaunchId launch, DateTimeOffset at) => _failed[launch] = at;

    /// <summary>Says <paramref name="launch"/>'s turn stopped on a usage limit.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When; the epoch when the test doesn't care.</param>
    public void HitLimit(LaunchId launch, DateTimeOffset? at = null) => _limited[launch] = at ?? DateTimeOffset.UnixEpoch;

    /// <inheritdoc/>
    public DateTimeOffset? TurnLimitAt(LaunchId launch) => _limited.TryGetValue(launch, out var at) ? at : null;

    public void MarkQuotaRefused(LaunchId launch) => _ = _quotaRefused.Add(launch);

    /// <inheritdoc/>
    public bool QuotaRefused(LaunchId launch) => _quotaRefused.Contains(launch);

    /// <inheritdoc/>
    public void MarkQuotaPaused(LaunchId launch, bool paused) => _ = paused ? _quotaPaused.Add(launch) : _quotaPaused.Remove(launch);

    /// <inheritdoc/>
    public bool QuotaPaused(LaunchId launch) => _quotaPaused.Contains(launch);

    /// <inheritdoc/>
    public bool RequestSwitch(LaunchId launch, SwitchPick? pick = null)
    {
        _picks[launch] = pick;
        return _switches.Add(launch) || pick is not null;
    }

    /// <inheritdoc/>
    public SwitchPick? SwitchPicked(LaunchId launch) => SwitchRequested(launch) ? _picks.GetValueOrDefault(launch) : null;

    /// <inheritdoc/>
    public void CancelSwitch(LaunchId launch) => _ = _switches.Remove(launch);

    /// <inheritdoc/>
    public bool SwitchRequested(LaunchId launch) => _switches.Contains(launch);

    /// <summary>Says a tool call started (<paramref name="running"/> true) or returned (false) on <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="running">Whether a tool call is in flight.</param>
    public void SetToolRunning(LaunchId launch, bool running) => _ = running ? _tools.Add(launch) : _tools.Remove(launch);

    /// <summary>Says a tool call started on <paramref name="launch"/> at <paramref name="at"/> and has not returned (the PreToolUse hook's file and its time).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When it started.</param>
    public void RunTool(LaunchId launch, DateTimeOffset at)
    {
        _ = _tools.Add(launch);
        _toolSince[launch] = at;
    }

    /// <inheritdoc/>
    public DateTimeOffset? ToolRunningSince(LaunchId launch) => _tools.Contains(launch) && _toolSince.TryGetValue(launch, out var at) ? at : null;

    /// <summary>Says <paramref name="launch"/>'s last turn left background work running (<paramref name="running"/> true) or none (false).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="running">Whether background work runs.</param>
    public void SetBackgroundRunning(LaunchId launch, bool running) => _ = running ? _background.Add(launch) : _background.Remove(launch);

    /// <inheritdoc/>
    public bool BackgroundRunning(LaunchId launch) => _background.Contains(launch);

    /// <summary>Says <paramref name="launch"/>'s turn ended at <paramref name="at"/> with background work (the Stop hook: the first time stands).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    public void Wait(LaunchId launch, DateTimeOffset at)
    {
        EndTurn(launch, at);
        _ = _background.Add(launch);
        _ = _since.TryAdd(launch, at);
    }

    /// <summary>Says the agent went on with a tool call (the PreToolUse hook).</summary>
    /// <param name="launch">The launch.</param>
    public void UseTool(LaunchId launch)
    {
        StartTurn(launch);
        _ = _since.Remove(launch);
    }

    /// <inheritdoc/>
    public DateTimeOffset? BackgroundSince(LaunchId launch) => _since.TryGetValue(launch, out var at) ? at : null;

    /// <inheritdoc/>
    public long? WaitingNoted(LaunchId launch) => _noted.TryGetValue(launch, out var sequence) ? sequence : null;

    /// <inheritdoc/>
    public void MarkWaitingNoted(LaunchId launch, long? sequence)
    {
        if (sequence is { } set)
        {
            _noted[launch] = set;
        }
        else
        {
            _ = _noted.Remove(launch);
        }
    }

    /// <summary>Says a new turn started on <paramref name="launch"/> (the prompt hook deleted the files).</summary>
    /// <param name="launch">The launch.</param>
    public void StartTurn(LaunchId launch)
    {
        _ = _turns.Remove(launch);
        _ = _failed.Remove(launch);
    }

    /// <summary>Says <paramref name="launch"/>'s session started a turn from a prompt at <paramref name="at"/> (a skill launch's UserPromptSubmit hook touched its file).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    /// <param name="owner">True for the owner's own prompt, false for a background task's notice.</param>
    public void Prompt(LaunchId launch, DateTimeOffset at, bool owner = true)
    {
        _prompts[launch] = at;
        if (owner)
        {
            _ownerPrompts[launch] = at;
        }
    }

    /// <inheritdoc/>
    public DateTimeOffset? OwnerPromptedAt(LaunchId launch) => _ownerPrompts.TryGetValue(launch, out var at) ? at : PromptedAt(launch);

    /// <inheritdoc/>
    public DateTimeOffset? PromptedAt(LaunchId launch) => _prompts.TryGetValue(launch, out var at) ? at : null;

    /// <summary>Runs <paramref name="step"/> once, right after a read has seen a turn end at <paramref name="turn"/> and before its caller has the answer: what a hook does between two reads.</summary>
    /// <param name="turn">The turn end that the read must see.</param>
    /// <param name="step">What happens then.</param>
    public void OnceAfterTurnRead(DateTimeOffset turn, Action step) => Volatile.Write(ref _afterTurnRead, Tuple.Create(turn, step));

    /// <inheritdoc/>
    public DateTimeOffset? TurnEndedAt(LaunchId launch)
    {
        DateTimeOffset? read = _turns.TryGetValue(launch, out var at) ? at : null;
        if (Volatile.Read(ref _afterTurnRead) is { } next && next.Item1 == read && ReferenceEquals(Interlocked.CompareExchange(ref _afterTurnRead, value: null, next), next))
        {
            next.Item2();
        }

        return read;
    }

    /// <inheritdoc/>
    public DateTimeOffset? TurnFailedAt(LaunchId launch) => _failed.TryGetValue(launch, out var at) ? at : null;

    /// <inheritdoc/>
    public bool ToolRunning(LaunchId launch) => _tools.Contains(launch);

    /// <inheritdoc/>
    public DateTimeOffset? NudgedAt(LaunchId launch) => _nudged.TryGetValue(launch, out var at) ? at : null;

    /// <inheritdoc/>
    public void MarkNudged(LaunchId launch, DateTimeOffset at) => _nudged[launch] = at;

    /// <inheritdoc/>
    public DateTimeOffset? RemindedAt(LaunchId launch) => _reminded.TryGetValue(launch, out var at) ? at : null;

    /// <inheritdoc/>
    public void MarkReminded(LaunchId launch, DateTimeOffset at) => _reminded[launch] = at;

    /// <inheritdoc/>
    public bool TakenOver(LaunchId launch) => _held.Contains(launch);

    /// <inheritdoc/>
    public void MarkTakenOver(LaunchId launch, bool taken) => _ = taken ? _held.Add(launch) : _held.Remove(launch);

    /// <inheritdoc/>
    public bool OwnerWaiting(LaunchId launch) => _waiting.Contains(launch);

    /// <inheritdoc/>
    public void MarkOwnerWaiting(LaunchId launch, bool waiting) => _ = waiting ? _waiting.Add(launch) : _waiting.Remove(launch);

    /// <inheritdoc/>
    public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) =>
        _open.TryGetValue(launch, out var proof) && string.Equals(proof, secret.Value, StringComparison.Ordinal)
            ? Unit.Value
            : SindriErrors.AuthLaunchSecret.With("the launch secret doesn't match an open launch");

    /// <inheritdoc/>
    public void Retire(LaunchId launch)
    {
        if (_open.TryGetValue(launch, out var proof))
        {
            _retired[launch] = proof;
        }
    }

    /// <inheritdoc/>
    public bool VerifyRetired(LaunchId launch, LaunchSecret secret) =>
        _retired.TryGetValue(launch, out var proof) && string.Equals(proof, secret.Value, StringComparison.Ordinal);

    /// <inheritdoc/>
    public bool Restore(LaunchId launch)
    {
        if (!_retired.Remove(launch, out var proof))
        {
            return false;
        }

        _open[launch] = proof;
        return true;
    }

    /// <inheritdoc/>
    public void Forget(LaunchId launch)
    {
        if (HadTurn(launch))
        {
            _ = _hadTurn.Add(launch);
        }

        _ = _open.Remove(launch);
        _ = _turns.Remove(launch);
        _ = _failed.Remove(launch);
        _ = _nudged.Remove(launch);
        _ = _held.Remove(launch);
        _ = _tools.Remove(launch);
        _ = _background.Remove(launch);
        _ = _reminded.Remove(launch);
        _ = _since.Remove(launch);
        _ = _noted.Remove(launch);
        _forgotten.Add(launch);
    }

    /// <inheritdoc/>
    public IReadOnlyList<LaunchId> Launches() => [.. _open.Keys];

    /// <inheritdoc/>
    public IReadOnlyList<LaunchId> SessionHomeLaunches() => [.. _homes];

    /// <inheritdoc/>
    public int SweepStale(DateTimeOffset now, TimeSpan olderThan, Func<LaunchId, bool> live)
    {
        ArgumentNullException.ThrowIfNull(live);
        var stale = _open.Keys.Where(launch => !live(launch)).ToList();
        foreach (var launch in stale)
        {
            _ = _open.Remove(launch);
            _swept.Add(launch);
        }

        var staleHomes = _homes.Where(launch => !live(launch)).ToList();
        foreach (var launch in staleHomes)
        {
            _ = _homes.Remove(launch);
            _swept.Add(launch);
        }

        return stale.Count + staleHomes.Count;
    }
}
