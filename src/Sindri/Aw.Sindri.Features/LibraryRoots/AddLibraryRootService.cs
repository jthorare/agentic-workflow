using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Appends a vault to 'context.sources.library.vaults'. Only the owner: it says what folders Sindri reads.</summary>
/// <param name="callers">The caller.</param>
/// <param name="vaults">Plans the edit.</param>
/// <param name="write">Checks and saves it.</param>
internal sealed class AddLibraryRootService(ICallerContextAccessor callers, IProfileVaultWriter vaults, LibraryProfileWrite write) : IService<AddLibraryRootRequest, LibraryRootResponse>
{
    public ValueTask<Result<LibraryRootResponse>> Handle(AddLibraryRootRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult<Result<LibraryRootResponse>>(OwnerCaller.RefusalUnlessOwner(callers, "adding a library folder") is { } refusal
            ? refusal
            : write.Save(vaults.PlanAddVault(request.Name ?? string.Empty, request.Path ?? string.Empty, request.Deny ?? [])));
    }
}
