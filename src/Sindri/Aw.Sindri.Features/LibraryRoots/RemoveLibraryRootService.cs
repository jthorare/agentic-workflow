using System.Text.Json;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Removes a vault from 'context.sources.library.vaults'. Only the owner.</summary>
/// <param name="callers">The caller.</param>
/// <param name="vaults">Plans the edit.</param>
/// <param name="write">Checks and saves it.</param>
internal sealed class RemoveLibraryRootService(ICallerContextAccessor callers, IProfileVaultWriter vaults, LibraryProfileWrite write) : IService<RemoveLibraryRootRequest, LibraryRootResponse>
{
    public ValueTask<Result<LibraryRootResponse>> Handle(RemoveLibraryRootRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(Remove(request.Name));
    }

    private Result<LibraryRootResponse> Remove(string name)
    {
        if (OwnerCaller.RefusalUnlessOwner(callers, "removing a library folder") is { } refusal)
        {
            return refusal;
        }

        if (string.Equals(name, "aw", StringComparison.Ordinal) || name.StartsWith("repo:", StringComparison.Ordinal))
        {
            return ContextErrors.LibraryInvalid.With($"'{name}' isn't a vault (fix: only folders you added can be removed; the aw folder has Turn off, repo folders follow the repo list)")
                .WithExtension("field", JsonSerializer.SerializeToElement("name", LibraryFieldJson.Default.String));
        }

        var plan = vaults.PlanRemoveVault(name);
        return plan.IsSuccess && !plan.Value.Changed
            ? SindriErrors.LibraryDocNotFound.With($"no library root named '{name}' (fix: pick one of the names Settings lists)")
            : write.Save(plan);
    }
}
