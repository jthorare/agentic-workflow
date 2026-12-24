using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Idle;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Features.LaneModel;
using Aw.Meta.Features.LaneRecycle;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.LaneContexts;

// #5440, #5410: Claude draws a suggested prompt in an empty input box. Nobody typed it, so the box is empty: a clear has worked and the lane is idle.
public sealed class SuggestedPromptTests
{
    private const string Digest = "/home/x/digests/t1-api-2026-10-17.md";
    private const string Model = "claude-opus-5-5";
    private const string Cleared = "It cleared the input box; run it again.";
    private const string Leftover = "leftover line";

    private readonly MetaWorld _world = new();

    private async Task Ready()
    {
        await _world.Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        var routing = new RoutingConfig(models: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["claude-code"] = [Model] });
        _ = await _world.Config.Save(team with { Routing = routing, Idle = new IdleConfig("20m") }, CancellationToken.None);
        _world.LaneFiles.Put(new LaneRecord("api", SessionId.From("s-api"), Agent: null, A.At(1)));
        _world.LaneSessions.Set(SuggestingPane.Session, "s-api");
        _world.LaneSessions.SetStatus(SuggestingPane.Session, "shell");
        _world.ClaudeTranscripts.PutUsage("s-api", 487_000, A.At(30));
        _world.Digests.Put(Digest, 1200, _world.Clock.GetUtcNow().AddMinutes(-5));
    }

    private LaneRecycleService Recycle(SuggestingPane claude)
    {
        var submitter = new PaneSubmitter(claude.Pane, _world.Delay);
        var runner = new RecycleRunner(submitter, _world.LaneSessions, _world.LaneFiles, _world.Log, _world.Delay, _world.Clock, new RecycleSettler(_world.Messages, _world.Sync, _world.Clock));
        return new LaneRecycleService(
            _world.Config,
            new RecycleGuard(_world.LaneFiles, _world.LaneSessions, _world.Digests, _world.Context, _world.Clock),
            runner,
            new SwitchRunner(submitter, _world.LaneSessions, _world.Runner, _world.Log, _world.Delay, _world.Clock),
            new RecycleWaiter(new InMemoryWaiterLauncher(), _world.LaneFiles, new InMemoryProcessLiveness(), _world.Beats, runner, _world.Log, _world.Clock));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Leftover, false)]
    [InlineData(Leftover + "\n", false)]
    [InlineData(Leftover, true)]
    [InlineData(Leftover + "\n", true)]
    public async Task Lane_recycle_says_the_box_is_cleared_when_Claude_suggests_a_prompt_in_it_again(string draft, bool drawnCursor)
    {
        await Ready();
        var claude = new SuggestingPane(_world, draft) { DrawnCursor = drawnCursor };

        var result = await Recycle(claude).Handle(new LaneRecycleRequest("api", Digest, DryRun: false), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(Cleared, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(string.Empty, claude.Box);
        Assert.Equal(0, claude.Enters);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Lane_model_says_the_box_is_cleared_when_Claude_suggests_a_prompt_in_it_again(bool drawnCursor)
    {
        await Ready();
        var claude = new SuggestingPane(_world, Leftover) { DrawnCursor = drawnCursor };
        var runner = new LaneModelRunner(new PaneSubmitter(claude.Pane, _world.Delay), claude.Pane, _world.Config, _world.Log, _world.Delay, _world.Clock);

        var result = await new LaneModelService(_world.Config, new LaneModelGuard(_world.LaneFiles, _world.LaneSessions), runner)
            .Handle(new LaneModelRequest("api", Model, Text: null, NoResume: false, DryRun: false), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(Cleared, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(string.Empty, claude.Box);
        Assert.Equal(0, claude.Enters);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Text_that_stays_in_the_box_is_never_called_cleared()
    {
        await Ready();
        var claude = new SuggestingPane(_world, Leftover + "\n") { IgnoreClear = true };

        var result = await Recycle(claude).Handle(new LaneRecycleRequest("api", Digest, DryRun: false), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("It could not clear the input box, which still shows '" + Leftover, result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Cleared, result.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lane_that_shows_a_suggestion_is_reported_idle(bool drawnCursor)
    {
        await Ready();

        Assert.Equal(["LANE IDLE api 32m"], await TwoLooks(new SuggestingPane(_world) { DrawnCursor = drawnCursor }));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_with_a_draft_in_its_box_is_not_reported_idle()
    {
        await Ready();

        Assert.Empty(await TwoLooks(new SuggestingPane(_world, "half a sentence")));
    }

    // Two looks, two minutes apart: the second reports a lane already past its limit.
    private async Task<IReadOnlyList<string>> TwoLooks(SuggestingPane claude)
    {
        var team = (await _world.Config.Load(CancellationToken.None)).Value with { Lanes = ["meta", "api"] };
        var reader = new IdleReader(_world.LaneFiles, _world.LaneSessions, _world.ClaudeTranscripts, claude.Pane, _world.Sessions, _world.Messages, _world.Beats);
        var monitor = new IdleMonitor(reader, _world.Values, _world.Owner, _world.Log, _world.Clock);
        _ = await monitor.Check(team, CancellationToken.None);
        _world.Clock.Advance(TimeSpan.FromMinutes(2));
        return await monitor.Check(team, CancellationToken.None);
    }
}
