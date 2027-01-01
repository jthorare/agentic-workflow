using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The launch rows the collector reads, by launch.</summary>
internal sealed class FakeLaunches : ILaunchViews
{
    private readonly Dictionary<LaunchId, LaunchRow> _rows = [];

    /// <summary>A started launch of <paramref name="agent"/> whose session id Sindri chose.</summary>
    public void Started(LaunchId launch, string session, LaunchMode mode = LaunchMode.Open, string agent = "claude-code") => _rows[launch] = new LaunchRow(
        launch, A.FirstItemId, Repo: null, mode, AgentId.From(agent), "engine", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: SessionId.From(session), ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(), Sequence: 1);

    public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(_rows.GetValueOrDefault(launch)));

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
}
