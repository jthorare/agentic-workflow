using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>The contract's stub (seam B): only the owner passes, and is refused with SND-BOARD-012 until W11 builds it.</summary>
/// <param name="callers">The caller.</param>
internal sealed class SetCardMergePermissionService(ICallerContextAccessor callers) : IService<SetCardMergePermissionRequest, SetCardMergePermissionResponse>
{
    public ValueTask<Result<SetCardMergePermissionResponse>> Handle(SetCardMergePermissionRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SetCardMergePermissionResponse>>(callers.Current is { Class: CallerClass.Human, IsMate: false }
            ? SindriErrors.BoardsNotBuilt.With("Setting a card's merge permission is not built yet; nothing is stored")
            : SindriErrors.AuthRefused.With("Only the owner changes a merge permission"));
}
