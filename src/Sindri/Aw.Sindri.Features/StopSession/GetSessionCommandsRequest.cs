using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.StopSession;

/// <summary>'GET /sindri/sessions/{provider}/{id}/commands' (issue 7150): the commands a stop of the agent would end with it.</summary>
/// <param name="Ref">The session's name.</param>
internal sealed record GetSessionCommandsRequest(SessionRef Ref) : IQuery<GetSessionCommandsResponse>;
