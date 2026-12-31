using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>Which graph run launched a session, from the launch's ledger rows: the shared <see cref="GraphLaunchRunsContract"/>, plus click and failed-launch ledger cases.</summary>
[Lane(TestLane.Unit)]
public sealed class LedgerGraphLaunchRunsTests : GraphLaunchRunsContract
{
    private static readonly AgentId _agent = AgentId.From("claude-code");
    private static readonly string _outcome = $"launch.outcome:{A.FirstLaunchId.Value}";

    private readonly SliceHarness _slice = new();
    private LeaseGrant? _grant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async ValueTask<IGraphLaunchRuns> Create()
    {
        _grant ??= await _slice.HoldLease();
        return new LedgerGraphLaunchRuns(_slice.Store, _slice.Events);
    }

    protected override ValueTask Record(IGraphLaunchRuns subject, LaunchId launch, WorkflowRunId? run) =>
        Append(EventTypes.LaunchStarted, Started(launch) with { Run = run?.Value, Node = run is null ? null : "agent" }, $"launch.outcome:{launch.Value}");

    [Fact]
    public async Task A_clicked_launch_belongs_to_no_run_before_its_start_is_recorded()
    {
        var subject = await Create();
        await Append(EventTypes.ItemOpenRequested, new ItemOpenRequested(A.FirstLaunchId, A.FirstItemId, LaunchMode.Open, _agent, "click"), $"item.open-requested:{A.FirstLaunchId.Value}");

        Assert.Null((await subject.RunOf(A.FirstLaunchId, Token)).Value);
    }

    [Fact]
    public async Task An_agent_launch_recorded_as_failed_is_an_error_since_the_row_names_no_run()
    {
        var subject = await Create();
        await Append(EventTypes.LaunchFailed, new LaunchFailed(A.FirstLaunchId, A.FirstItemId, "SND-LAUNCH-009", "The launch timed out"), _outcome);

        Assert.Equal(SindriErrors.LaunchNotFound.Code, (await subject.RunOf(A.FirstLaunchId, Token)).Error.Code);
    }

    [Fact]
    public async Task A_recipe_launch_recorded_as_failed_belongs_to_no_run()
    {
        var subject = await Create();
        await Append(EventTypes.LaunchFailed, new LaunchFailed(A.FirstLaunchId, A.FirstItemId, "SND-LAUNCH-009", "The launch timed out", Detail: null, InstanceAddress.From("ITM-00000000000000000000000000000001/spec/1")), _outcome);

        Assert.Null((await subject.RunOf(A.FirstLaunchId, Token)).Value);
    }

    protected override ValueTask Tie(IGraphLaunchRuns subject, LaunchId launch, Core.Ids.BoardCardId? card) =>
        Append(EventTypes.ItemOpenRequested, new ItemOpenRequested(launch, A.FirstItemId, LaunchMode.Open, _agent, "default") { Card = card, CardKnown = card is not null }, $"{EventTypes.ItemOpenRequested}:{launch.Value}");

    // why: an event written before the field has none, and such a card gets no files
    [Fact]
    public async Task A_request_without_the_known_field_stamps_nothing()
    {
        var subject = await Create();
        var card = Core.Ids.BoardCardId.From("brd-card-1");
        await Append(EventTypes.ItemOpenRequested, new ItemOpenRequested(A.FirstLaunchId, A.FirstItemId, LaunchMode.Open, _agent, "default") { Card = card }, $"{EventTypes.ItemOpenRequested}:{A.FirstLaunchId.Value}");

        Assert.Equal(card, (await subject.CardOf(A.FirstLaunchId, TestContext.Current.CancellationToken)).Value);
        Assert.Null((await subject.StampedCardOf(A.FirstLaunchId, TestContext.Current.CancellationToken)).Value);
    }

    protected override ValueTask Converse(IGraphLaunchRuns subject, LaunchId launch, string session) =>
        Append(EventTypes.LaunchStarted, Started(launch) with { SessionId = Core.Ids.SessionId.From(session) }, $"launch.outcome:{launch.Value}");

    private static LaunchStarted Started(LaunchId launch) =>
        new(launch, A.FirstItemId, LaunchMode.Open, _agent, SessionId: null, "sindri", new LaunchViewer("warp", "Warp", ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:abc");

    private async ValueTask Append<T>(string type, T payload, string key)
    {
        _grant ??= await _slice.HoldLease();
        var appended = await _slice.Store.Append(_slice.Events.Entry(type, payload, key, A.FirstItemId.Value), _grant, Token);
        Assert.True(appended.IsSuccess);
    }
}
