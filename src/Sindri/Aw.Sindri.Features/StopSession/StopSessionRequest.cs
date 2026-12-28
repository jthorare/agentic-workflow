using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.StopSession;

/// <summary>'POST /sindri/sessions/{provider}/{id}/stop' (issue 7150): a person ends one agent that Sindri started. Its conversation is kept.</summary>
/// <param name="Ref">The session's name.</param>
internal sealed record StopSessionRequest(SessionRef Ref) : ICommand<StopSessionResponse>;
