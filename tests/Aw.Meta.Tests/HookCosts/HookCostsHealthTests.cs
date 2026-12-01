using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Features.Health;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.HookCosts;

// health shows one line naming the hooks over a budget, and never changes its attention verdict for it.
public sealed class HookCostsHealthTests
{
    private readonly MetaWorld _world = new();
    private readonly InMemoryHookCostFiles _files = new();
    private readonly InMemoryHookBudgetStore _store = new() { Defaults = """{"default":{"durationMs":10000}}""" };

    private async Task<HealthResponse> Health()
    {
        var service = new HealthService(
            new HostProbe(_world.Processes, _world.Resources, new OomPolicyCheck(_world.Runner, _world.Paths), new ScriptStaleCheck(_world.Runner, _world.Paths), new BinaryStaleCheck(_world.Runner, new InMemoryInstalledBinaries(), new InMemoryBuildInfo(), _world.Values, _world.Paths), overrides: null, new HookBudgetCheck(_files, _store, _world.Clock)),
            new LaneCheck(_world.Config, new MissingLanes(_world.Sessions, _world.Messages, _world.Lanes), _world.LaneHealth, _world.Context),
            new OrphanKiller(_world.Processes, _world.Log, _world.Clock),
            _world.Values,
            _world.Config,
            Worlds.Advisor(_world),
            _world.Clock);
        var result = await service.Handle(new HealthRequest(KillOrphans: false), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_hook_over_a_budget_health_shows_no_line()
    {
        _files.Put("s-1", HookCostLine.Of("done-gate", us: 55_087));

        var health = await Health();

        Assert.Null(health.HookCosts);
        Assert.False(health.Attention);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_over_its_budget_shows_one_line_with_the_setting_and_never_raises_attention()
    {
        _files.Put("s-1", HookCostLine.Of("done-gate", us: 12_100_000));
        _files.Put("s-2", HookCostLine.Of("scope-gate", us: 11_000_000));

        var health = await Health();
        var again = await Health();

        Assert.Equal("2 over budget (done-gate p95 12.1 s > 10 s, set AW_HOOK_BUDGET_DONE_GATE_DURATIONMS; scope-gate p95 11 s > 10 s, set AW_HOOK_BUDGET_SCOPE_GATE_DURATIONMS)", health.HookCosts);
        Assert.False(health.Attention);
        Assert.Equal(health.HookCosts, again.HookCosts);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hook_the_wrapper_skips_says_skipped_in_the_line()
    {
        _store.Defaults = """{"default":{"durationMs":10000},"advisory":["sindri-tasks"]}""";
        _store.Box = """{"hooks":{"sindri-tasks":{"enforce":"skip"}}}""";
        _files.Put("s-1", string.Concat(Enumerable.Repeat(HookCostLine.Of("sindri-tasks", us: 12_100_000), 20)));
        _files.Put("s-2", HookCostLine.Of("scope-gate", us: 11_000_000));

        var health = await Health();

        Assert.Equal("2 over budget (sindri-tasks p95 12.1 s > 10 s, skipped, set AW_HOOK_BUDGET_SINDRI_TASKS_DURATIONMS; scope-gate p95 11 s > 10 s, set AW_HOOK_BUDGET_SCOPE_GATE_DURATIONMS)", health.HookCosts);
        Assert.False(health.Attention);
    }
}
