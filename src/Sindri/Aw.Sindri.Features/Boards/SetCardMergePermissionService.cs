using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>The contract's stub (seam B): only the owner passes, and is refused with SND-BOARD-012 until W11 builds it.</summary>
/// <param name="callers">The caller.</param>
[AwCommand]
internal sealed class SetCardMergePermissionService(ICallerContextAccessor callers) : IService<SetCardMergePermissionRequest, SetCardMergePermissionResponse>
{
    public ValueTask<Result<SetCardMergePermissionResponse>> Handle(SetCardMergePermissionRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SetCardMergePermissionResponse>>(OwnerCaller.RefusalUnlessOwner(callers, "changing a merge permission")
            ?? SindriErrors.BoardsNotBuilt.With("Setting a card's merge permission is not built yet; nothing is stored"));
}
