using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Boards;

/// <summary>The contract's stub (seam B): refuses with SND-BOARD-012 until W11 builds it.</summary>
internal sealed class MergeCardService : IService<MergeCardRequest, MergeCardResponse>
{
    public ValueTask<Result<MergeCardResponse>> Handle(MergeCardRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<MergeCardResponse>>(SindriErrors.BoardsNotBuilt.With("Merging from Sindri is not built yet; nothing was merged"));
}
