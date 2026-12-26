using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A start or a resume that failed, as the rail says it (<see cref="BoardCardRailTests"/>, continued).</summary>
public sealed partial class BoardCardRailTests
{
    // a refusal with the route 'wake' says why the last start failed: a press still works
    [Fact]
    public Task A_start_that_failed_says_why_above_a_start_that_stays() => OnRail(Fresh, frame: null, (_, panel, _) =>
    {
        Assert.Equal(
            ("The agent didn't start in time.", "Press Start to try again."),
            (Named<TextBlock>(panel, "DetailRailTitle").Text, Named<TextBlock>(panel, "DetailRailBody").Text));
        Assert.True(Named<Button>(panel, "DetailRailButton").IsEffectivelyVisible);
        return Task.CompletedTask;
    }, Failed("none"));

    [Fact]
    public Task A_resume_that_failed_says_why_beside_a_resume_that_stays() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = Failed("ended") };
        await hub.LoadReplies(Token);
        Settle(window);

        Assert.Equal("The agent didn't start in time. Press Start to try again.", hub.RailBarText);
        Assert.True(Named<Button>(panel, "DetailRailResume").IsEffectivelyVisible);
    });

    private static CardAgentSeatView Failed(string state) =>
        new(Occupant: "none", State: state, Route: "wake", Resumable: string.Equals(state, "ended", StringComparison.Ordinal), Refusal: new CardSeatRefusalView("SND-LAUNCH-009", "The agent didn't start in time.", "Press Start to try again."));
}
