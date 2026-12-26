using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card's run takes a line in the rail, so its terminal keeps the height (issues 6809 and 6533).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardRailHeightTests : FrameHost
{
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["> "],"cursor":{"x":2,"y":0},"w":60,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";
    private const int Steps = 17;

    /// <summary>The card's newest run.</summary>
    public enum Run
    {
        None,
        Finished,
        Running,
        Failed,
    }

    private readonly FakeTerminalConnector _connector = new() { Script = [Ready, Screen], StaysOpen = true };

    public static TheoryData<Run, bool, int, int> Rails()
    {
        var rows = new TheoryData<Run, bool, int, int>();
        foreach (var run in Enum.GetValues<Run>())
        {
            foreach (var (width, height) in new[] { (1600, 1000), (1280, 800) })
            {
                rows.Add(run, p2: true, width, height);   // the wide rail: the agent's screen is up
                rows.Add(run, p2: false, width, height);   // the narrow rail: no agent yet
            }
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(Rails))]
    public Task The_terminal_keeps_most_of_the_rail(Run run, bool agent, int width, int height) => OnCard(run, agent, width, height, (window, shell, panel) =>
    {
        var rail = Named<Border>(panel, "BoardCardDetailRoot");
        var terminal = TerminalOf(panel, agent);
        Assert.True(terminal.Bounds.Height > rail.Bounds.Height / 2, string.Create(CultureInfo.InvariantCulture, $"terminal {terminal.Bounds.Height} of a rail of {rail.Bounds.Height}"));
        Assert.Equal(run is Run.Running ? 1 : 0, Pills(panel).Count);
        AssertStatusLineWhole(panel, window, terminal, agent);
        return Task.CompletedTask;
    });

    [Theory]
    [MemberData(nameof(Rails))]
    public Task Opened_steps_scroll_and_leave_the_terminal_its_room(Run run, bool agent, int width, int height) => OnCard(run, agent, width, height, (window, shell, panel) =>
    {
        var toggle = panel.GetVisualDescendants().OfType<Button>().SingleOrDefault(static b => string.Equals(b.Name, "DetailRunStepsToggle", StringComparison.Ordinal) && b.IsEffectivelyVisible);
        if (run == Run.None)
        {
            Assert.Null(toggle);
            return Task.CompletedTask;
        }

        Assert.NotNull(toggle);
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var scroll = Named<ScrollViewer>(panel, "DetailRunStepsScroll");
        Assert.Equal(Steps, Pills(panel).Count);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, string.Create(CultureInfo.InvariantCulture, $"{scroll.Extent.Height} in {scroll.Viewport.Height}: the list must scroll"));
        var terminal = TerminalOf(panel, agent);
        Assert.True(terminal.Bounds.Height >= 200, string.Create(CultureInfo.InvariantCulture, $"terminal {terminal.Bounds.Height}"));
        AssertStatusLineWhole(panel, window, terminal, agent);

        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(run is Run.Running ? 1 : 0, Pills(panel).Count);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(true, 1280, 800, 348)]
    [InlineData(false, 1280, 800, 344)]
    [InlineData(true, 1600, 1000, 548)]
    [InlineData(false, 1600, 1000, 544)]
    public Task A_failed_runs_error_shows_without_scrolling(bool agent, int width, int height, int floor) => OnCard(Run.Failed, agent, width, height, (window, shell, panel) =>
    {
        var reason = Named<SelectableTextBlock>(panel, "DetailStopReason");
        var scroll = reason.FindAncestorOfType<ScrollViewer>()!;
        var error = reason.Text!.IndexOf("Error: ", StringComparison.Ordinal);
        var bottom = reason.TextLayout.HitTestTextPosition(error).Bottom;

        Assert.True(error > 0 && bottom <= scroll.Viewport.Height, string.Create(CultureInfo.InvariantCulture, $"the Error line ends at {bottom} in a box of {scroll.Viewport.Height}"));
        var terminal = TerminalOf(panel, agent).Bounds.Height;
        Assert.True(terminal >= floor, string.Create(CultureInfo.InvariantCulture, $"terminal {terminal}"));
        return Task.CompletedTask;
    });

    private static Control TerminalOf(BoardCardDetailPanel panel, bool agent) =>
        agent ? panel.ChatTerminal : Named<Border>(panel, "DetailRailEmpty");

    private static List<Border> Pills(BoardCardDetailPanel panel) =>
        [.. panel.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("board-run-step") && b.IsEffectivelyVisible)];

    // issue 6533: nothing is drawn over the line above the terminal
    private static void AssertStatusLineWhole(BoardCardDetailPanel panel, Window window, Control terminal, bool agent)
    {
        var status = Named<TextBlock>(panel, "DetailChatStatus");
        Assert.Equal(agent, status.IsEffectivelyVisible);
        if (agent)
        {
            var bottom = status.TranslatePoint(new Point(0, status.Bounds.Height), window)!.Value.Y;
            Assert.True(bottom <= terminal.TranslatePoint(default, window)!.Value.Y, "the status line is covered");
        }
    }

    private static BoardCardView Card(Run run, bool agent)
    {
        var card = BoardSamples.Card("crd_1", agent ? "In Progress" : "To Do", "Plan the route for the morning delivery round and print the list", sessions: agent ? 1 : 0);
        return run == Run.None ? card : card with { LatestRun = Summary(run) };
    }

    private static BoardCardRunSummaryView Summary(Run run)
    {
        if (run == Run.Finished)
        {
            return Ended("succeeded", Steps + 1, error: null);
        }

        return run == Run.Running
            ? Ended("running", 9, error: null) with { EndedAt = null }
            : Ended("failed", 9, "node 'step_9' failed: exit: the agent exited with code 1; the printer refused the delivery list three times, check the paper and the cable");
    }

    // every step before the current one is done; a current one past the last means all are
    private static BoardCardRunSummaryView Ended(string status, int current, string? error)
    {
        var t0 = BoardSamples.Noon.AddHours(-1);
        var at = current <= Steps ? current.ToString(CultureInfo.InvariantCulture) : null;
        var steps = Enumerable.Range(1, Steps).Select(i => new BoardCardRunStepView(
            string.Create(CultureInfo.InvariantCulture, $"step_{i}"), string.Create(CultureInfo.InvariantCulture, $"Check the delivery list {i}"),
            i < current ? "succeeded" : i == current ? status : "pending", t0, i < current ? t0.AddMinutes(2) : null, i < current ? 120 : null)).ToList();
        return new BoardCardRunSummaryView(
            "card-plan-build@1:1", "card-plan-build", status, error, t0, t0.AddMinutes(58),
            CurrentStepId: at is null ? null : "step_" + at, CurrentStepTitle: at is null ? null : "Check the delivery list " + at,
            CompletedSteps: current - 1, TotalSteps: Steps, Steps: steps);
    }

    private Task OnCard(Run run, bool agent, int width, int height, Func<Window, ShellViewModel, BoardCardDetailPanel, Task> body) => OnUi(async () =>
    {
        Terminal = _connector;
        Server.SeedBoards(BoardSamples.Board([Card(run, agent)], [], leftBehind: 0, BoardSamples.Github));
        Server.CardReplies = FakeSindriApi.NoAgentRead;
        var (window, shell) = await Connected(width: width, height: height);
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        Settle(window);
        shell.Board.SelectCard(shell.Board.Columns.SelectMany(static c => c.Cards).Single());
        await shell.Board.LoadReplies(Token);
        await Until(window, () => window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Any(static p => p.IsEffectivelyVisible));
        if (agent)
        {
            await Until(window, () => shell.Board.DetailTerminal.State == TerminalState.Attached);
        }

        Settle(window);
        await body(window, shell, window.GetVisualDescendants().OfType<BoardCardDetailPanel>().First(static p => p.IsEffectivelyVisible));
    });
}
