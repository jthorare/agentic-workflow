using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What stands on a page when it comes up is not news; what changes on it is.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenMarksPageTests
{
    private const string Changed = "The question changed. Check your answer.";

    [Fact]
    public Task A_standing_error_is_not_spoken_when_its_page_comes_back() => OnUi(shown =>
    {
        shown.Urgent.Text = "Not sent";
        shown.Look();
        shown.Wait();
        for (var times = 0; times < 2; times++)
        {
            shown.Page.IsVisible = false;
            shown.Look();
            shown.Page.IsVisible = true;
            shown.Look();
            shown.Wait();
        }

        Assert.Empty(shown.Said);
    });

    [Fact]
    public Task An_error_of_a_page_that_is_left_before_its_second_ends_is_not_spoken() => OnUi(shown =>
    {
        shown.Look();
        shown.Urgent.Text = "Not sent";
        shown.Look();
        shown.Page.IsVisible = false;
        shown.Look();
        shown.Wait();
        shown.Page.IsVisible = true;
        shown.Look();
        shown.Wait();

        Assert.Empty(shown.Said);
    });

    [Fact]
    public Task An_error_of_a_page_that_is_covered_before_its_second_ends_is_not_spoken() => OnUi(shown =>
    {
        shown.Look();
        shown.Urgent.Text = "Not sent";
        shown.Look();
        shown.Covered = true;
        shown.Wait();
        shown.Covered = false;
        shown.Look();
        shown.Wait();

        Assert.Empty(shown.Said);
    });

    [Fact]
    public Task Picking_a_card_with_an_old_note_is_quiet() => OnUi(shown =>
    {
        var first = Note(Card("a"), words: null);
        shown.Rows.Children.Add(first);
        shown.Open();

        shown.Rows.Children.Remove(first);
        shown.Rows.Children.Add(Note(Card("b"), Changed));
        shown.Look();

        Assert.Empty(shown.Said);
    });

    // why: the note comes with a card that is new, under the same row
    [Fact]
    public Task A_question_that_changes_under_a_draft_is_spoken() => OnUi(shown =>
    {
        var before = Note(Card("a"), words: null);
        shown.Rows.Children.Add(before);
        shown.Open();

        shown.Rows.Children.Remove(before);
        shown.Rows.Children.Add(Note(Card("a"), Changed));
        shown.Look();

        Assert.Equal([(Changed, true)], shown.Said);
    });

    // why: every changed question has the same words, and each card's is news of its own
    [Fact]
    public Task A_second_card_whose_question_changes_is_spoken_too() => OnUi(shown =>
    {
        var one = Note(Card("a"), words: null);
        var two = Note(Card("b"), words: null);
        shown.Rows.Children.Add(one);
        shown.Rows.Children.Add(two);
        shown.Open();
        var changed = Note(Card("a"), Changed);
        shown.Rows.Children.Remove(one);
        shown.Rows.Children.Add(changed);
        shown.Look();
        shown.Clock.Advance(TimeSpan.FromSeconds(10));

        shown.Rows.Children.Remove(two);
        shown.Rows.Children.Add(Note(Card("b"), Changed));
        shown.Look();

        Assert.Equal([(Changed, true), (Changed, true)], shown.Said);
    });

    // why: the reason of a row that has gone moves to the line at the bottom; it was heard on the card
    [Fact]
    public Task Words_that_move_from_a_card_to_a_line_are_not_spoken_again() => OnUi(shown =>
    {
        var card = Note(Card("a"), words: null);
        shown.Rows.Children.Add(card);
        shown.Open();
        card.Text = "Refused";
        shown.Look();
        shown.Clock.Advance(TimeSpan.FromSeconds(10));

        var line = SpokenPage.Marked(AutomationLiveSetting.Assertive);
        line.Text = "Refused";
        shown.Rows.Children.Remove(card);
        shown.Rows.Children.Add(line);
        shown.Look();

        Assert.Equal([("Refused", true)], shown.Said);
    });

    private static NeedsYouCard Card(string id) => new("Title", "Line", "Question?", []) { Id = id, Key = id };

    private static TextBlock Note(NeedsYouCard card, string? words)
    {
        var text = new TextBlock { DataContext = card, Text = words };
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Assertive);
        return text;
    }

    private static Task OnUi(Action<SpokenPage> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenMarksPageTests).Assembly).Dispatch(
        () =>
        {
            using var shown = new SpokenPage();
            body(shown);
        },
        TestContext.Current.CancellationToken);
}
