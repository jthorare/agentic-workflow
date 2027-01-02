using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The agents a person opened, each in a folder, for the cleanup of their worktrees.</summary>
internal sealed class OpenedLaunches : ILaunchViews
{
    private readonly Dictionary<LaunchId, LaunchRow> _rows = [];

    /// <summary>Sets an agent: running without <paramref name="endedAt"/>.</summary>
    public void Set(LaunchId launch, string folder, DateTimeOffset at, DateTimeOffset? endedAt, LaunchState state = LaunchState.Started) => _rows[launch] = new LaunchRow(
        launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "click", state, at, OutcomeAt: null, Code: null, Message: null, Stage: null,
        SessionId: null, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null,
        endedAt is { } ended ? new LaunchEnd(SessionEndReason.Exit, 0, ended) : null, new LaunchStep(), Sequence: 1)
    { Folder = folder };

    public void Forget(LaunchId launch) => _ = _rows.Remove(launch);

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyList<LaunchRow>>([.. _rows.Values]));

    public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();
}
