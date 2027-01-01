using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Store;

internal sealed partial class SqliteIndexStore
{
    public async ValueTask<Result<IVectorStage>> OpenVectorStage(RepoName repo, CancellationToken cancellationToken)
    {
        _files.EnsureDirectory();
        var path = _files.VectorsPath(repo);
        if (IndexFiles.TryLockAlone(path) is not { } alone)
        {
            return CodeIndexErrors.IndexBusy.With($"Another embed run of '{repo.Value}' has its vectors open.");
        }

        var handedOver = false;
        try
        {
            var opened = await SqliteVectorStage.Open(path, alone, cancellationToken).ConfigureAwait(false);
            handedOver = opened.IsSuccess;
            return opened.IsError ? opened.Error : opened.Value;
        }
        finally
        {
            if (!handedOver)
            {
                await alone.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
