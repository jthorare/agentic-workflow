using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>Stop the control plane: record the stop, release the lease, shut the process down. The agent sessions go on (issue 6025) unless <paramref name="Agents"/> is set.</summary>
/// <param name="Reason">Why: a client asked, a signal, or the port was taken.</param>
/// <param name="Agents">True ends every agent session with the stop (<c lang="bash">sindri stop --agents</c>).</param>
public sealed record StopProcessRequest(StopReason Reason, bool Agents = false) : ICommand<StopProcessResponse>;
