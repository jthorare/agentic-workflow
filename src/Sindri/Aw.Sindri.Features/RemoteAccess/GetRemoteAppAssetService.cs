using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Serves the remote page's files to a caller on the remote port only: on Sindri's own port there is no such page.</summary>
/// <param name="assets">The files.</param>
/// <param name="store">Reads the install id for the readiness answer.</param>
/// <param name="callers">The current caller.</param>
internal sealed class GetRemoteAppAssetService(IRemoteAppAssets assets, IPairedDeviceStore store, ICallerContextAccessor callers) : IService<GetRemoteAppAssetRequest, RemoteAppAsset>
{
    /// <summary>The path under /app of the readiness answer: who answers on this port and which install, and nothing else, for a caller with no credential.</summary>
    internal const string ReadyPath = "ready";

    /// <inheritdoc/>
    public async ValueTask<Result<RemoteAppAsset>> Handle(GetRemoteAppAssetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.RemoteHuman })
        {
            return SindriErrors.RemotePageNotFound.With("There is no such page here");
        }

        if (string.Equals(request.Path, ReadyPath, StringComparison.Ordinal))
        {
            var install = await store.InstallKey(cancellationToken).ConfigureAwait(false);
            // why: the id is 32 hex characters from the ledger, so the document needs no escaping
            return install.IsError ? install.Error : new RemoteAppAsset("application/json", Encoding.UTF8.GetBytes($$"""{"service":"sindri-remote","installId":"{{install.Value}}"}"""));
        }

        return assets.Find(request.Path) is { } asset ? asset : SindriErrors.RemotePageNotFound.With("There is no such page here");
    }
}
