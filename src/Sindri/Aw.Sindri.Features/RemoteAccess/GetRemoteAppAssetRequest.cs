using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Reads one file of the remote page (GET /app and /app/{path} on the remote port). Open before pairing: the page is where a device pairs.</summary>
/// <param name="Path">The path under /app, without a leading slash; empty for the page itself.</param>
internal sealed record GetRemoteAppAssetRequest(string Path) : IQuery<RemoteAppAsset>;
