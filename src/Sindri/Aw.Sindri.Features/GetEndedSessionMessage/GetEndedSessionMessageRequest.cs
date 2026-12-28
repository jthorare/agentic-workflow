using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.GetEndedSessionMessage;

/// <summary>What a recently ended session said last (GET /sindri/sessions/{provider}/{id}/last-message; issue 7009).</summary>
/// <param name="Ref">The session's name.</param>
internal sealed record GetEndedSessionMessageRequest(SessionRef Ref) : IQuery<GetEndedSessionMessageResponse>;
