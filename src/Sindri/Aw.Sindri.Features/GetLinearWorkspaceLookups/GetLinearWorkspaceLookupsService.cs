using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.GetLinearWorkspaceLookups;

/// <summary>The choices of every Linear filter (issue 5257).</summary>
internal sealed class GetLinearWorkspaceLookupsService : IService<GetLinearWorkspaceLookupsRequest, LinearWorkspaceLookupsResponse>
{
    public ValueTask<Result<LinearWorkspaceLookupsResponse>> Handle(GetLinearWorkspaceLookupsRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The workspace's lookups aren't served yet (issue 5257).");
}
