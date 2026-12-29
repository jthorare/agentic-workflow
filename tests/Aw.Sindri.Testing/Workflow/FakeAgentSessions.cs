using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>An <see cref="IAgentSessions"/> in memory: a launch is live until the test ends it, and spends what the test records. A test writes on its own thread while a watch reads. Held to <see cref="AgentSessionsContract"/>.</summary>
public sealed class FakeAgentSessions : IAgentSessions
{
    private readonly ConcurrentDictionary<LaunchId, AgentSessionState> _ended = [];
    private readonly ConcurrentDictionary<LaunchId, (int Sample, long Tokens)> _usage = [];

    /// <summary>Ends <paramref name="launch"/>'s session; a second end changes nothing.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="reason">Exit, lost or idle.</param>
    /// <param name="exitCode">The exit code for an exit.</param>
    public void End(LaunchId launch, SessionEndReason reason, int? exitCode = null) => _ = _ended.TryAdd(launch, new AgentSessionState(reason switch { SessionEndReason.Exit => AgentSessionEnd.Exit, SessionEndReason.Lost => AgentSessionEnd.Lost, SessionEndReason.Idle => AgentSessionEnd.Idle, SessionEndReason.Interrupted => AgentSessionEnd.Interrupted, SessionEndReason.Limit => throw new ArgumentOutOfRangeException(nameof(reason), reason, "a limit end is not an agent session state yet"), _ => throw new ArgumentOutOfRangeException(nameof(reason)) }, exitCode));

    /// <summary>Ends <paramref name="launch"/>'s session as a sandbox limit kill; a second end changes nothing.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="kind">Memory or wall.</param>
    /// <param name="limit">The limit.</param>
    /// <param name="peak">The most the session used.</param>
    public void EndByLimit(LaunchId launch, LimitKind kind, long limit, long peak)
    {
        var ended = new AgentSessionLimit(kind == LimitKind.Memory ? AgentLimitKind.Memory : AgentLimitKind.Wall, limit, peak);
        _ = _ended.TryAdd(launch, new AgentSessionState(AgentSessionEnd.Limit, ExitCode: null, ended.Detail, Refused: false, ended));
    }

    /// <summary>Records a cumulative usage sample; an earlier sample number than the latest changes nothing.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="sample">The sample's number, from 1.</param>
    /// <param name="tokens">Input and output tokens so far.</param>
    public void Spend(LaunchId launch, int sample, long tokens) =>
        _ = _usage.AddOrUpdate(launch, static (_, next) => next, static (_, latest, next) => next.Sample > latest.Sample ? next : latest, (Sample: sample, Tokens: tokens));

    /// <inheritdoc/>
    public ValueTask<Result<AgentSessionState>> Watch(LaunchId launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<AgentSessionState>>(_ended.GetValueOrDefault(launch, AgentSessionState.Live));

    /// <inheritdoc/>
    public ValueTask<Result<long>> Usage(LaunchId launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<long>>(_usage.TryGetValue(launch, out var latest) ? latest.Tokens : 0L);
}
