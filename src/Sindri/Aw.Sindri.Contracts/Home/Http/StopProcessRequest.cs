namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Stop the control plane: record the stop, release the lease, shut the process down. The agent sessions go on (issue 6025) unless <paramref name="Agents"/> is set.</summary>
/// <param name="Reason">Why: a client asked, a signal, or the port was taken.</param>
/// <param name="Agents">True ends every agent session with the stop (<c lang="bash">sindri stop --agents</c>).</param>
public sealed record StopProcessRequest(StopReason Reason, bool Agents = false);
