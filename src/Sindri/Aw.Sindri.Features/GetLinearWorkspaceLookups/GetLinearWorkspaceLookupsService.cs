using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.GetLinearWorkspaceLookups;

/// <summary>
/// The choices of every Linear filter (issue 5257), from stored data only, so they don't depend on the issues a page happens to list and they are served while Linear is down.
/// A part whose last sync failed is named in the answer beside its last stored rows. Context refuses a session (SND-CONTEXT-020), and that refusal comes through as it is.
/// </summary>
/// <param name="facts">The stored Linear data.</param>
/// <param name="callers">The current caller.</param>
internal sealed class GetLinearWorkspaceLookupsService(ILinearSideFacts facts, ICallerContextAccessor callers) : IService<GetLinearWorkspaceLookupsRequest, LinearWorkspaceLookupsResponse>
{
    public async ValueTask<Result<LinearWorkspaceLookupsResponse>> Handle(GetLinearWorkspaceLookupsRequest request, CancellationToken cancellationToken) =>
        callers.Current is null
            ? SindriErrors.AuthRefused.With("the Linear lookups need a caller")
            : await facts.WorkspaceLookups(cancellationToken).ConfigureAwait(false);
}
