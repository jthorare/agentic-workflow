using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Controls;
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
    private static readonly bool[] _openThenShut = [true, false];
    private static readonly Vector _down = new(0, 20);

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

    // #7459 drew "Try it" on every started card, and the actions took a second line from the terminal
    [Theory]
    [InlineData(1280, 800)]
    [InlineData(1600, 1000)]
    public Task The_actions_of_a_started_card_stay_on_one_line(int width, int height) => OnCard(Run.Failed, agent: true, width, height, (window, shell, panel) =>
    {
        var actions = Named<WrapPanel>(panel, "DetailActions");
        var shown = actions.Children.Where(static c => c.IsEffectivelyVisible).ToList();
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"card-actions-{width}"));

        Assert.Equal(4, shown.Count);   // the move, Open in Rex, Try it, Peek
        Assert.All(shown, c => Assert.True(c.Bounds.Top < shown[0].Bounds.Bottom, string.Join(" | ", shown.Select(static b => b.Bounds)) + string.Create(CultureInfo.InvariantCulture, $" in {actions.Bounds.Width}")));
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

    [Fact]
    public Task A_click_on_steps_leaves_the_keys_in_the_terminal() => OnCard(Run.Finished, agent: true, 1280, 800, async (window, shell, panel) =>
    {
        Click(window, panel.ChatTerminal);
        var toggle = Named<Button>(panel, "DetailRunStepsToggle");
        foreach (var open in _openThenShut)
        {
            Click(window, toggle);

            Assert.Equal(open, shell.Board.SelectedCard!.StepsOpen);
            Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
            await TypesAtTheAgent(window, open);
        }
    });

    [Theory]
    [InlineData(PhysicalKey.Space)]
    [InlineData(PhysicalKey.Enter)]
    public Task Steps_pressed_from_the_keyboard_keeps_the_focus(PhysicalKey key) => OnCard(Run.Finished, agent: true, 1280, 800, (window, shell, panel) =>
    {
        var toggle = Named<Button>(panel, "DetailRunStepsToggle");
        Click(window, panel.ChatTerminal);
        _ = toggle.Focus(NavigationMethod.Tab);
        foreach (var open in _openThenShut)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Settle(window);

            Assert.Equal(open, shell.Board.SelectedCard!.StepsOpen);
            Assert.True(toggle.IsFocused);
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task Another_card_or_another_run_starts_the_boxes_at_the_top() => OnCards([Failed("crd_1"), Failed("crd_2")], agent: false, 1280, 800, (window, shell, panel) =>
    {
        OpenSteps(window, panel);
        _ = Choose(window, shell, "crd_2");
        OpenSteps(window, panel);
        var card = Choose(window, shell, "crd_1");
        ScrollViewer[] boxes = [Named<ScrollViewer>(panel, "DetailStopScroll"), Named<ScrollViewer>(panel, "DetailRunStepsScroll")];

        // news of the same run keeps the place
        ScrollDown(window, boxes);
        card.Update(Failed("crd_1") with { Worktrees = ["round"] });
        Settle(window);
        Assert.All(boxes, static box => Assert.Equal(_down, box.Offset));

        var next = Failed("crd_1");
        card.Update(next with { LatestRun = next.LatestRun! with { RunId = "card-plan-build@1:2" } });
        Settle(window);
        Assert.All(boxes, static box => Assert.Equal(default, box.Offset));

        ScrollDown(window, boxes);
        _ = Choose(window, shell, "crd_2");
        Assert.All(boxes, static box => Assert.Equal(default, box.Offset));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(1600, 1000)]
    public Task The_last_message_arrives_without_taking_the_terminals_height_or_its_keys(int width, int height) => OnCard(Run.Finished, agent: true, width, height, async (window, shell, panel) =>
    {
        Click(window, panel.ChatTerminal);
        var card = shell.Board.SelectedCard!;
        card.LastMessage = null;
        Settle(window);
        var before = panel.ChatTerminal.Bounds;
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"card-without-message-{width}"));

        var message = new StepMessageViewModel(static _ => Task.FromResult(Results.Success(new StepMessageView("said", "plan", 0, "Plan it", "The export can go out as CSV or as JSON.\n\nWhich one do you want?\n" + string.Join('\n', Enumerable.Range(1, 200).Select(static i => string.Create(CultureInfo.InvariantCulture, $"- file {i} of the delivery list")))))));
        await message.Load(Token);
        card.LastMessage = message;
        Settle(window);

        var open = Named<Button>(panel, "DetailLastMessageButton");
        Assert.True(open.IsEffectivelyVisible);
        Assert.Equal(before, panel.ChatTerminal.Bounds);
        Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
        await TypesAtTheAgent(window, open: true);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"card-last-message-button-{width}"));

        Click(window, open);
        var flyout = Assert.IsType<Flyout>(open.Flyout);
        Assert.True(flyout.IsOpen);
        var text = Assert.IsType<Control>(flyout.Content, exactMatch: false).GetVisualDescendants().OfType<SelectableTextBlock>().Single(static t => string.Equals(t.Name, "LastMessageText", StringComparison.Ordinal));
        Assert.Equal(message.Text, text.Text);
        Settle(window);
        Assert.All(text.GetVisualAncestors().OfType<ScrollViewer>(), static s => Assert.True(s.Extent.Width <= s.Viewport.Width, string.Create(CultureInfo.InvariantCulture, $"the message is {s.Extent.Width} wide in a popup of {s.Viewport.Width}")));
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"card-last-message-open-{width}"));
        Assert.Equal(before, panel.ChatTerminal.Bounds);
    });

    private static BoardCardViewModel Choose(Window window, ShellViewModel shell, string id)
    {
        shell.Board.SelectCard(shell.Board.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, id, StringComparison.Ordinal)));
        Settle(window);
        return shell.Board.SelectedCard!;
    }

    private static void OpenSteps(Window window, BoardCardDetailPanel panel)
    {
        Named<Button>(panel, "DetailRunStepsToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
    }

    private static void ScrollDown(Window window, ScrollViewer[] boxes)
    {
        foreach (var box in boxes)
        {
            box.Offset = _down;
        }

        Settle(window);
    }

    private static BoardCardView Failed(string id) =>
        BoardSamples.Card(id, "To Do", "Plan the route for the morning delivery round and print the list", sessions: 0) with { LatestRun = Summary(Run.Failed) };

    // what is typed reaches the agent
    private async Task TypesAtTheAgent(Window window, bool open)
    {
        var text = open ? "q" : "w";
        var sent = _connector.Sent.Count;
        window.KeyPressQwerty(open ? PhysicalKey.Q : PhysicalKey.W, RawInputModifiers.None);
        window.KeyTextInput(text);
        await Until(window, () => _connector.Sent.Skip(sent).Any(m => m.Contains("\"" + text + "\"", StringComparison.Ordinal)));
    }

    private static void Click(Window window, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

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

    private Task OnCard(Run run, bool agent, int width, int height, Func<Window, ShellViewModel, BoardCardDetailPanel, Task> body) =>
        OnCards([Card(run, agent)], agent, width, height, body);

    // the first card is the chosen one
    private Task OnCards(BoardCardView[] cards, bool agent, int width, int height, Func<Window, ShellViewModel, BoardCardDetailPanel, Task> body) => OnUi(async () =>
    {
        Terminal = _connector;
        Server.SeedBoards(BoardSamples.Board(cards, [], leftBehind: 0, BoardSamples.Github));
        Server.CardReplies = FakeSindriApi.NoAgentRead;
        var (window, shell) = await Connected(width: width, height: height);
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        Settle(window);
        shell.Board.SelectCard(shell.Board.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, cards[0].Card.Id, StringComparison.Ordinal)));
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
