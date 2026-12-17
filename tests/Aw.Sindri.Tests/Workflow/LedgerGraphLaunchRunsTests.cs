using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>Which graph run launched a session, from the launch's ledger rows: the run an agent node's 'launch.started' names, none for a click or a recipe, and an error while nothing says.</summary>
[Lane(TestLane.Unit)]
public sealed class LedgerGraphLaunchRunsTests
{
    private static readonly AgentId _agent = AgentId.From("claude-code");
    private static readonly string _outcome = $"launch.outcome:{A.FirstLaunchId.Value}";

    private readonly SliceHarness _slice = new();
    private LeaseGrant? _grant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_agent_nodes_launch_belongs_to_its_run()
    {
        await Append(EventTypes.LaunchStarted, Started() with { Run = "nightly@3:12", Node = "agent" }, _outcome);

        Assert.Equal(WorkflowRunId.From("nightly@3:12"), (await Subject().RunOf(A.FirstLaunchId, Token)).Value);
    }

    [Fact]
    public async Task A_started_launch_that_names_no_run_belongs_to_none()
    {
        await Append(EventTypes.LaunchStarted, Started(), _outcome);

        Assert.Null((await Subject().RunOf(A.FirstLaunchId, Token)).Value);
    }

    [Fact]
    public async Task A_clicked_launch_belongs_to_no_run_before_its_start_is_recorded()
    {
        await Append(EventTypes.ItemOpenRequested, new ItemOpenRequested(A.FirstLaunchId, A.FirstItemId, LaunchMode.Open, _agent, "click"), $"item.open-requested:{A.FirstLaunchId.Value}");

        Assert.Null((await Subject().RunOf(A.FirstLaunchId, Token)).Value);
    }

    [Fact]
    public async Task A_launch_nothing_recorded_yet_is_an_error_and_never_no_run()
    {
        var answer = await Subject().RunOf(A.FirstLaunchId, Token);

        Assert.Equal(SindriErrors.LaunchNotFound.Code, answer.Error.Code);
    }

    [Fact]
    public async Task An_agent_launch_recorded_as_failed_is_an_error_since_the_row_names_no_run()
    {
        await Append(EventTypes.LaunchFailed, new LaunchFailed(A.FirstLaunchId, A.FirstItemId, "SND-LAUNCH-009", "The launch timed out"), _outcome);

        Assert.Equal(SindriErrors.LaunchNotFound.Code, (await Subject().RunOf(A.FirstLaunchId, Token)).Error.Code);
    }

    [Fact]
    public async Task A_recipe_launch_recorded_as_failed_belongs_to_no_run()
    {
        await Append(EventTypes.LaunchFailed, new LaunchFailed(A.FirstLaunchId, A.FirstItemId, "SND-LAUNCH-009", "The launch timed out", Detail: null, InstanceAddress.From("ITM-00000000000000000000000000000001/spec/1")), _outcome);

        Assert.Null((await Subject().RunOf(A.FirstLaunchId, Token)).Value);
    }

    private static LaunchStarted Started() =>
        new(A.FirstLaunchId, A.FirstItemId, LaunchMode.Open, _agent, SessionId: null, "sindri", new LaunchViewer("warp", "Warp", ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:abc");

    private LedgerGraphLaunchRuns Subject() => new(_slice.Store, _slice.Events);

    private async Task Append<T>(string type, T payload, string key)
    {
        _grant ??= await _slice.HoldLease();
        var appended = await _slice.Store.Append(_slice.Events.Entry(type, payload, key, A.FirstItemId.Value), _grant, Token);
        Assert.True(appended.IsSuccess);
    }
}
