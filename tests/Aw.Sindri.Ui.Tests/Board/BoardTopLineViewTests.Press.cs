using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Api.Boards;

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
    [InlineData(false)]
    [InlineData(true)]
    public Task Answer_for_a_card_the_filter_hides_opens_its_panel_and_leaves_its_column_as_it_was(bool collapsed)
    {
        CardQuestionSamples.Serve(_server, choices: ["100 rows", "1000 rows"]);
        return OnBoard((window, hub) =>
        {
            var column = hub.Columns.Single(static c => c.All.Count > 0);
            column.IsCollapsed = collapsed;
            hub.FilterQuery = "nothing matches this";
            Settle(window);

            Named<Button>(window, "BoardUrgentButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.Equal(("crd_1", collapsed), (hub.SelectedCard?.Id, column.IsCollapsed));
            return Task.CompletedTask;
        }, width: 1440, Choosing);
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
