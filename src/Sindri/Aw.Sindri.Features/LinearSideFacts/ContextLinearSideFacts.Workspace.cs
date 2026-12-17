using Aw.Kernel;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.LinearSideFacts;

/// <content>The choices of every picked team at once (issue 5257).</content>
internal sealed partial class ContextLinearSideFacts
{
    public ValueTask<Result<LinearWorkspaceLookupsResponse>> WorkspaceLookups(CancellationToken cancellationToken) =>
        throw new NotSupportedException("The workspace's lookups aren't read yet (issue 5257).");
}
