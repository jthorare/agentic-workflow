using Aw.Kernel;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>Removes the worktrees of ended workflow runs (issue 6199). Not written yet.</summary>
internal sealed class EndedRunTrees(IViewReader views, BoardRepos repos, CardRunWorktrees runTrees, IWorktreeRegistry registry, IWorktreeInspector inspector,
    TrackedWorktreeRemoval removal, WorktreeAgents agents, ILaunchWorktrees worktrees, EndedRunKept kept, IRepoScanTree folders, TimeProvider clock)
{
    public ValueTask<Result<int>> Run(CancellationToken cancellationToken) => throw new NotSupportedException();
}
