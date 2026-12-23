using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Reads where remote access stands (GET /sindri/remote, 'sindri remote status').</summary>
internal sealed record GetRemoteStatusRequest : IQuery<RemoteStatusResponse>;
