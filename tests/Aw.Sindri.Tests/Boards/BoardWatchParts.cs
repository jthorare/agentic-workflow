using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Worktrees;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Builds the part of 'board-pr-sweep' that tracks and binds worktrees (issue 5328) over a views harness; by default the registry can't be read, so no row is released, and no PR is known.</summary>
internal static class BoardWatchParts
{
    internal static BoardWorktreeWatch Watch(this ViewsHarness views, IOpenPrHeads? heads = null, IWorktreeRegistry? registry = null, FakeRepoScanTree? origins = null) =>
        new(views.Views, views.Progress, registry ?? new FakeWorktreeRegistry(), heads ?? new NoHeads(), views.Origins(origins), new WorktreeEvents(views.Slice.Store, views.Slice.Events));

    internal static BoardRepos Origins(this ViewsHarness views, FakeRepoScanTree? origins = null) =>
        new(views.Slice.Profiles, origins ?? new FakeRepoScanTree(), views.Slice.Clock, new DefaultBoardsSeen());

    private sealed class NoHeads : IOpenPrHeads
    {
        public ValueTask<Result<IReadOnlyList<OpenPrHead>?>> Open(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyList<OpenPrHead>?>(value: null));
    }
}
