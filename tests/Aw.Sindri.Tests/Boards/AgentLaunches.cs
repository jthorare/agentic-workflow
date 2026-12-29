using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Launches of which the test needs only the agent, and whether each continues an older conversation.</summary>
internal sealed class AgentLaunches : ILaunchViews
{
    private readonly Dictionary<LaunchId, LaunchRow> _rows = [];

    /// <summary>True when the view can't be read.</summary>
    public bool Broken { get; init; }

    public void Add(LaunchId launch, string agent, LaunchMode mode = LaunchMode.Open, LaunchId? resumes = null) => _rows[launch] = new LaunchRow(
        launch, A.FirstItemId, Repo: null, mode, AgentId.From(agent), "click", LaunchState.Started, DateTimeOffset.UnixEpoch, OutcomeAt: null, Code: null, Message: null, Stage: null,
        SessionId: null, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(), Sequence: 1)
    { Resumes = resumes };

    public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Broken ? SindriErrors.WakeOutOfUsage.With("the view is broken") : Results.Success(_rows.GetValueOrDefault(launch)));

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
}
