using Aw.Meta.Core;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Features.LaneModel;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.LaneModel;

// A Claude lane stopped at a per-model usage limit moves to another Claude model in its own pane: Escape closes the limit menu, /model <m> is typed like lane-recycle types /clear, and the new model goes to routing.lanes.
public sealed class LaneModelTests
{
    private const string Model = "claude-opus-5-5";
    private const string ModelLine = "/model claude-opus-5-5";

    private readonly MetaWorld _world = new();

    private LaneModelService Service()
    {
        var delay = _world.Delay;
        return new LaneModelService(_world.Config, new LaneModelGuard(_world.LaneFiles, _world.LaneSessions), new LaneModelRunner(new PaneSubmitter(_world.Panes, delay), _world.Panes, _world.Config, _world.Log, delay, _world.Clock));
    }

    private async Task Ready(string screen = LimitScreens.Menu, LaneAgent? agent = null, int width = 160)
    {
        await _world.Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        var routing = new RoutingConfig(models: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["claude-code"] = ["claude-fable-5-2", Model, "claude-sonnet-5-5"], ["codex"] = ["gpt-5.5"] });
        _ = await _world.Config.Save(team with { Routing = routing }, CancellationToken.None);
        _world.LaneFiles.Put(new LaneRecord("api", SessionId.From("s-old"), agent, A.At(1)));
        _world.LaneSessions.Set("t1-api", "s-old");
        _world.Panes.Put("t1-api", "claude");
        _world.Panes.SetWidth("t1-api", width);
        _world.Panes.Show("t1-api", screen);
        _world.Panes.ShowAfterEscape("t1-api", LimitScreens.Limited);
        _world.Panes.ShowAfterSubmit("t1-api", ModelLine, LimitScreens.Confirmed);
    }

    private async Task<Kernel.Result<LaneModelResponse>> Run(string lane = "api", string model = Model, string? text = null, bool noResume = false, bool dryRun = false) =>
        await Service().Handle(new LaneModelRequest(lane, model, text, noResume, dryRun), CancellationToken.None);

    private async Task<LaneRoute?> RoutedLane() => (await _world.Config.Load(CancellationToken.None)).Value.Routing.Lanes.GetValueOrDefault("api");

    [Fact, Trait("Lane", "unit")]
    public async Task A_limited_lane_gets_Escape_then_the_model_command_then_the_resume_line_and_the_model_is_written_to_routing_and_logged()
    {
        await Ready();

        var result = await Run();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(1, _world.Panes.Escapes);
        Assert.Equal([("t1-api", ModelLine), ("t1-api", $"continue: your model was switched to {Model} after a usage limit; resume exactly where you stopped")], _world.Panes.Woken);
        Assert.True(result.Value.MenuDismissed);
        Assert.True(result.Value.Resumed);
        Assert.Contains("Set model to Opus 5.5", result.Value.Confirmation, StringComparison.Ordinal);
        Assert.Equal(new LaneRoute(LaneAgent.ClaudeCode, Model), await RoutedLane());
        Assert.Contains("switched lane api model to " + Model, Assert.Single(_world.Log.Lines), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_with_no_menu_gets_no_Escape()
    {
        await Ready(screen: LimitScreens.Limited);

        var result = await Run();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(0, _world.Panes.Escapes);
        Assert.False(result.Value.MenuDismissed);
        Assert.Equal(ModelLine, _world.Panes.Woken[0].Line);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_menu_that_stays_open_stops_the_switch_after_the_bounded_Escapes_and_the_error_shows_the_pane()
    {
        await Ready();
        _world.Panes.ShowAfterEscape("t1-api", LimitScreens.Menu);

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Contains("Add funds to continue", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(LaneModelRunner.EscapeTries, _world.Panes.Escapes);
        Assert.Empty(_world.Panes.Woken);
        Assert.Null(await RoutedLane());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_confirmation_from_Claude_Code_exits_with_the_pane_and_changes_nothing_else()
    {
        await Ready();
        _world.Panes.ShowAfterSubmit("t1-api", ModelLine, LimitScreens.Limited);

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Contains(Model, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal([("t1-api", ModelLine)], _world.Panes.Woken);
        Assert.Null(await RoutedLane());
        Assert.Empty(_world.Log.Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_confirmation_left_from_an_earlier_switch_does_not_count()
    {
        await Ready(screen: LimitScreens.EarlierConfirmation);
        _world.Panes.ShowAfterSubmit("t1-api", ModelLine, "  ⎿  Set model to Opus 5.5 and saved as your default for new sessions\n❯ /model claude-opus-5-5\n  ⎿  Model not found\n" + LimitScreens.Rule + "\n❯ \n" + LimitScreens.Rule + "\n");

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Null(await RoutedLane());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_resume_types_the_model_command_only()
    {
        await Ready();

        var result = await Run(noResume: true);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([("t1-api", ModelLine)], _world.Panes.Woken);
        Assert.False(result.Value.Resumed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_given_resume_line_replaces_the_default()
    {
        await Ready();

        var result = await Run(text: "carry on with the review");

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([("t1-api", ModelLine), ("t1-api", "carry on with the review")], _world.Panes.Woken);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_routing_entry_that_sent_the_lane_to_another_agent_is_replaced_by_the_Claude_model()
    {
        await Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Routing = team.Routing with { Lanes = new Dictionary<string, LaneRoute>(StringComparer.Ordinal) { ["api"] = new("codex", "gpt-5.5"), ["ui"] = new("claude-code", "claude-sonnet-5-5") } } }, CancellationToken.None);

        var result = await Run();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(new LaneRoute(LaneAgent.ClaudeCode, Model), await RoutedLane());
        Assert.Equal(new LaneRoute("claude-code", "claude-sonnet-5-5"), (await _world.Config.Load(CancellationToken.None)).Value.Routing.Lanes["ui"]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dry_run_lists_the_steps_and_sends_nothing()
    {
        await Ready();

        var result = await Run(dryRun: true);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.True(result.Value.DryRun);
        Assert.Contains(result.Value.Steps, static s => s.Contains("Escape", StringComparison.Ordinal));
        Assert.Contains(result.Value.Steps, static s => s.Contains(ModelLine, StringComparison.Ordinal));
        Assert.Contains(result.Value.Steps, static s => s.Contains("routing.lanes.api.model", StringComparison.Ordinal));
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Escapes);
        Assert.Equal(0, _world.Panes.Enters);
        Assert.Null(await RoutedLane());
        Assert.Empty(_world.Log.Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dry_run_with_no_resume_has_no_resume_step()
    {
        await Ready();

        var result = await Run(dryRun: true, noResume: true);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.DoesNotContain(result.Value.Steps, static s => s.Contains("resume", StringComparison.OrdinalIgnoreCase));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unknown_lane_is_AW_META_016()
    {
        await Ready();

        var result = await Run(lane: "nope");

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.UnknownLane.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_model_the_team_config_does_not_list_for_Claude_Code_is_refused_with_the_listed_ones()
    {
        await Ready();

        var result = await Run(model: "gpt-5.5");

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.Invalid.Code, result.Error.Code);
        Assert.Contains("claude-sonnet-5-5", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Escapes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_non_Claude_lane_is_refused_and_gets_no_keys()
    {
        await Ready(agent: new LaneAgent("codex", "codex", Hooks: true));

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.ModelSwitchRefused.Code, result.Error.Code);
        Assert.Contains("codex", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _world.Panes.Escapes);
        Assert.Empty(_world.Panes.Woken);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_meta_lane_is_refused_because_this_command_runs_inside_its_own_turn()
    {
        await Ready();
        _world.Panes.Put("t1-meta", "claude");
        _world.LaneSessions.Set("t1-meta", "s-meta");

        var result = await Run(lane: "meta");

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.ModelSwitchRefused.Code, result.Error.Code);
        Assert.Empty(_world.Panes.Woken);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_with_no_live_Claude_session_is_refused_and_gets_no_keys()
    {
        await Ready();
        _world.LaneSessions.End("t1-api");

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.ModelSwitchRefused.Code, result.Error.Code);
        Assert.Contains("t1-api", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _world.Panes.Escapes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pane_below_the_minimum_width_gets_no_keys()
    {
        await Ready(width: 5);

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.PaneTooNarrow.Code, result.Error.Code);
        Assert.Equal(0, _world.Panes.Escapes);
        Assert.Empty(_world.Panes.Woken);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_confirm_after_the_model_command_gets_Enter_and_the_switch_then_counts()
    {
        await Ready(screen: LimitScreens.Limited);
        _world.Panes.ShowAfterSubmit("t1-api", ModelLine, LimitScreens.SwitchConfirm);
        _world.Panes.ShowAfterBareEnter("t1-api", LimitScreens.Confirmed);

        var result = await Run(noResume: true);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([("t1-api", ModelLine)], _world.Panes.Woken);
        Assert.Equal(2, _world.Panes.Enters);
        Assert.Equal(new LaneRoute(LaneAgent.ClaudeCode, Model), await RoutedLane());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pane_already_on_the_confirm_gets_Enter_and_no_second_model_command()
    {
        await Ready(screen: LimitScreens.SwitchConfirm);
        _world.Panes.ShowAfterBareEnter("t1-api", LimitScreens.Confirmed);

        var result = await Run(noResume: true);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(1, _world.Panes.Enters);
        Assert.Equal(new LaneRoute(LaneAgent.ClaudeCode, Model), await RoutedLane());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_confirm_with_the_cursor_on_No_is_refused_and_Enter_is_not_pressed()
    {
        var onNo = LimitScreens.SwitchConfirm.Replace("❯ 1. Yes", "  1. Yes", StringComparison.Ordinal).Replace("  2. No", "❯ 2. No", StringComparison.Ordinal);
        await Ready(screen: onNo);

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Contains("No, go back", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _world.Panes.Enters);
        Assert.Null(await RoutedLane());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_confirm_that_stays_after_Enter_stops_the_switch()
    {
        await Ready(screen: LimitScreens.Limited);
        _world.Panes.ShowAfterSubmit("t1-api", ModelLine, LimitScreens.SwitchConfirm);

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Null(await RoutedLane());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dry_run_mentions_the_confirm()
    {
        await Ready();

        var result = await Run(dryRun: true);

        Assert.Contains(result.Value.Steps, static s => s.Contains("Yes, switch", StringComparison.Ordinal));
    }
}
