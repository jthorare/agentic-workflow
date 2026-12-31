using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6076: what a press of "Answer" may and may not do, and which words a line without room cuts.</summary>
public sealed partial class BoardTopLineViewTests
{
    private const string LongTitle = "Show the sync queue on the status page so that people see what still waits, how long it has waited, who holds it, "
        + "what it waits for, and which of the other things in the queue can go on without it until the answer is there";

    private static ComposedBoardView LongAsking { get; } =
        BoardTopLineSamples.Board(BoardTopLineSamples.Asking("crd_a", LongTitle, 30, "100 rows or 1000 rows?"));

    private static ComposedBoardView Choosing { get; } =
        BoardSamples.Board([CardQuestionSamples.Waiting(column: "In Review")], [], leftBehind: 0, BoardSamples.Github);

    [Fact]
    public Task A_held_Enter_on_Answer_chooses_nothing_until_it_is_released()
    {
        CardQuestionSamples.Serve(_server, choices: ["100 rows", "1000 rows"]);
        return OnBoard((window, _) =>
        {
            Assert.True(Named<Button>(window, "BoardUrgentButton").Focus(NavigationMethod.Tab));
            PressEnter(window);
            PressEnter(window);   // the key repeats while it is held
            var whileHeld = _server.AnsweredSteps.Count;
            ReleaseEnter(window);
            PressEnter(window);
            ReleaseEnter(window);

            Assert.Equal(0, whileHeld);
            Assert.Equal("100 rows", Assert.Single(_server.AnsweredSteps).Body.Choice);
            return Task.CompletedTask;
        }, width: 1440, Choosing);
    }

    [Fact]
    public Task A_long_title_is_cut_on_a_wide_line_and_the_counts_and_the_filter_stay() => OnBoard((window, _) =>
    {
        Assert.True(Named<Border>(window, "BoardFacts").IsEffectivelyVisible, "the counts stay");
        Assert.True(Named<TextBox>(window, "BoardFilterBox").IsEffectivelyVisible, "the filter stays");
        Assert.True(Named<TextBlock>(window, "BoardUrgentTitle").TextLayout.TextLines[0].HasCollapsed, "the title is cut");
        return Task.CompletedTask;
    }, width: 1440, LongAsking);

    [Fact]
    public Task A_narrow_line_cuts_the_title_and_keeps_why_the_card_waits_whole() => OnBoard((window, _) =>
    {
        var line = Named<Control>(window, "BoardUrgentText");
        var reason = Named<TextBlock>(window, "BoardUrgentReason");

        Assert.True(Named<TextBlock>(window, "BoardUrgentTitle").TextLayout.TextLines[0].HasCollapsed, "the title is cut");
        Assert.False(reason.TextLayout.TextLines[0].HasCollapsed);
        Assert.True(reason.Bounds.Width > 0 && reason.TranslatePoint(new Point(reason.Bounds.Width, 0), line)!.Value.X <= line.Bounds.Width + 0.5, "why it waits is whole");
        return Task.CompletedTask;
    }, width: 1000, LongAsking);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public Task Answer_for_a_card_a_filter_hides_clears_the_filter_and_focuses_the_first_choice(bool collapsed, bool radar)
    {
        CardQuestionSamples.Serve(_server, choices: ["100 rows", "1000 rows"]);
        return OnBoard((window, hub) =>
        {
            var column = hub.Columns.Single(static c => c.All.Count > 0);
            column.IsCollapsed = collapsed;
            hub.FilterQuery = radar ? string.Empty : "nothing matches this";
            hub.SetRadar(radar);
            Settle(window);

            Named<Button>(window, "BoardUrgentButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.Null(hub.SelectedCard);
            Assert.Equal((string.Empty, false, false), (hub.FilterQuery, hub.IsRadarOn, column.IsCollapsed));
            Assert.Equal("100 rows", AutomationProperties.GetName(Assert.IsType<Button>(window.FocusManager?.GetFocusedElement())));
            return Task.CompletedTask;
        }, width: 1440, Choosing);
    }

    [Fact]
    public Task Answer_for_a_hidden_card_without_choices_opens_its_panel_and_keeps_the_filter() => OnBoard((window, hub) =>
    {
        hub.FilterQuery = "nothing matches this";
        Settle(window);

        Named<Button>(window, "BoardUrgentButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal(("crd_a", "nothing matches this"), (hub.SelectedCard?.Id, hub.FilterQuery));
        return Task.CompletedTask;
    }, width: 1440, LongAsking);

    // why: headless text is about twice as wide as the app's, so 170 px here holds the first words of a question in the app's font with room to spare
    [Fact]
    public Task With_a_panel_open_at_the_smallest_window_the_question_starts_on_the_line()
    {
        var asking = BoardTopLineSamples.Board(
            BoardTopLineSamples.Asking("crd_a", LongTitle, 30, "Which limit should the export use when a caller asks for more?"),
            BoardTopLineSamples.Waiting("crd_b", "Round fees", 5));
        return OnBoard((window, hub) =>
        {
            hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_b", StringComparison.Ordinal)));
            Settle(window);

            var reason = Named<TextBlock>(window, "BoardUrgentReason");
            Assert.True(reason.Bounds.Width >= 170, string.Create(CultureInfo.InvariantCulture, $"the question has {reason.Bounds.Width} px of {Named<Border>(window, "BoardStrip").Bounds.Width}"));
            Assert.Contains("BoardMenuWorkflows", Assert.IsType<MenuFlyout>(Named<Button>(window, "BoardMenuButton").Flyout).Items.OfType<MenuItem>().Select(static i => i.Name), StringComparer.Ordinal);
            return Task.CompletedTask;
        }, width: 1000, asking, asking with { Board = asking.Board with { Id = "brd_other", Name = "Other" } });
    }

    [Fact]
    public Task A_long_question_is_cut_on_a_wide_line_and_the_counts_and_the_filter_stay()
    {
        var question = "Which limit should the export use when a caller asks for more than one hundred rows at once, and what should the ones that ask today be told?";
        return OnBoard((window, _) =>
        {
            Assert.True(Named<Border>(window, "BoardFacts").IsEffectivelyVisible, "the counts stay");
            Assert.True(Named<TextBox>(window, "BoardFilterBox").IsEffectivelyVisible, "the filter stays");
            Assert.True(Named<TextBlock>(window, "BoardUrgentReason").TextLayout.TextLines[0].HasCollapsed, "the question is cut");
            Assert.Contains(question, ToolTip.GetTip(Named<Border>(window, "BoardUrgentText")) as string, StringComparison.Ordinal);
            return Task.CompletedTask;
        }, width: 1440, BoardTopLineSamples.Board(BoardTopLineSamples.Asking("crd_a", "Export totals", 30, question)));
    }

    private static void PressEnter(Window window)
    {
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);
    }

    private static void ReleaseEnter(Window window)
    {
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);
    }
}
