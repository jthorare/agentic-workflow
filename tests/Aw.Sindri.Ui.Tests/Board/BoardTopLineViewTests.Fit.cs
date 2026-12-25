using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6076: "Answer" leads to the choices, and a narrow line keeps why the card waits.</summary>
public sealed partial class BoardTopLineViewTests
{
    [Fact]
    public Task Answer_for_a_question_with_choices_on_the_card_focuses_its_first_choice_without_the_panel()
    {
        CardQuestionSamples.Serve(_server, choices: ["100 rows", "1000 rows"]);
        return OnBoard((window, hub) =>
        {
            Named<Button>(window, "BoardUrgentButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.Null(hub.SelectedCard);
            var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
            Assert.Equal("100 rows", AutomationProperties.GetName(focused));
            var face = focused.GetVisualAncestors().OfType<Border>().First(static b => b.Classes.Contains("board-card"));
            var scroll = Named<ScrollViewer>(window, "BoardScroll");
            var left = face.TranslatePoint(default, scroll)!.Value.X;
            Assert.True(left >= -0.5 && left + face.Bounds.Width <= scroll.Bounds.Width + 0.5, "the whole card is in view");
            return Task.CompletedTask;
        }, width: 1440, BoardSamples.Board([CardQuestionSamples.Waiting(column: "In Review")], [], leftBehind: 0, BoardSamples.Github));
    }

    [Fact]
    public Task A_narrow_line_drops_what_is_said_elsewhere_before_it_cuts_why_the_card_waits()
    {
        var asking = BoardTopLineSamples.Board(
            BoardTopLineSamples.Asking("crd_a", "Show the sync queue on the status page so that people see what still waits", 30, "100 rows or 1000 rows?"));
        return OnBoard((window, _) =>
        {
            Assert.True(Named<ComboBox>(window, "BoardPicker").IsEffectivelyVisible, "the picker says the board's name");
            var line = Named<Control>(window, "BoardUrgentText");

            Assert.False(Named<Border>(window, "BoardFacts").IsEffectivelyVisible);
            Assert.False(Named<TextBlock>(window, "BoardName").IsEffectivelyVisible);
            var reason = Named<TextBlock>(window, "BoardUrgentReason");
            Assert.False(reason.TextLayout.TextLines[0].HasCollapsed);
            Assert.True(reason.Bounds.Width > 0 && reason.TranslatePoint(new Point(reason.Bounds.Width, 0), line)!.Value.X <= line.Bounds.Width + 0.5, "why it waits is whole");
            return Task.CompletedTask;
        }, width: 1000, asking, asking with { Board = asking.Board with { Id = "brd_other", Name = "Other" } });
    }
}
