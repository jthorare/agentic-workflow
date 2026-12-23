using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Which device is calling (GET /app/session on the remote port): how the page learns it is paired.</summary>
internal sealed record GetRemoteSessionRequest : IQuery<RemoteSessionResponse>;
