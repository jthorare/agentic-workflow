using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SessionExit;

/// <summary>'POST /sessions/{launch}/exit' (API spec §8.1, class issue): 'session wrap' says the agent exited with a code, proven by the launch secret.</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="Secret">The launch secret (header X-Sindri-Launch-Secret).</param>
/// <param name="ExitCode">The agent's exit code.</param>
/// <param name="SessionId">The agent's own session id, if wrap read one the last heartbeat didn't carry, otherwise null.</param>
/// <param name="Limit">The sandbox limit that ended the agent, or null for an ordinary exit.</param>
public sealed record SessionExitRequest(
    LaunchId LaunchId,
    LaunchSecret Secret,
    int ExitCode,
    SessionId? SessionId = null,
    LimitEnd? Limit = null) : IIssue<SessionExitResponse>
{
    /// <summary>True when the agent's terminal was closed under it.</summary>
    public bool TerminalClosed { get; init; }
}
