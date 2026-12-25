using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.StopSession;

/// <summary>POST /sindri/sessions/{provider}/{id}/stop (#3023): stop the session's process, named by the pid and start time the person saw.</summary>
internal sealed record StopSessionRequest(SessionRef Ref, int Pid, long StartTicks) : ICommand<CommandAccepted>;
