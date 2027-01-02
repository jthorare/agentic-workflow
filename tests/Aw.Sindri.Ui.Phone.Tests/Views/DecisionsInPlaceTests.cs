using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What a person decides stands where they look: on the card, above the box, and near the top of a chat.</summary>
[Trait("Lane", "integration")]
public sealed class DecisionsInPlaceTests
{
    private const double Closed = 381;
    private const double Open = 866;

    // why: with the Mate's buttons on a row of their own the first message started at 117
    [Fact]
    public Task The_Mate_s_first_message_starts_at_75_points_at_the_most_on_the_closed_phone() => OnUi(() =>
    {
        var window = Show("9-mate", Closed);
        var first = Bubbles(window)[0];
        // why: the chat opens at its end, and the first message may have rolled up
        first.FindAncestorOfType<ScrollViewer>()!.Offset = default;
        Settle();
        Assert.InRange(Top(first, window), 50, 75);
        window.Close();
    });

    [Theory]
    [InlineData("9-mate", Closed)]
    [InlineData("9-mate", Open)]
    [InlineData("12-session-chat", Closed)]
    [InlineData("12-session-chat", Open)]
    public Task A_pull_request_with_a_button_has_no_raw_address_over_it(string fixture, double width) => OnUi(() =>
    {
        var window = Show(fixture, width);
        var said = window.GetVisualDescendants().OfType<SelectableTextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty).ToList();
        Assert.Contains(said, static t => t.Contains("The pull request is acme/shop#88.", StringComparison.Ordinal));
        Assert.DoesNotContain(said, static t => t.Contains("https://", StringComparison.Ordinal));
        _ = Assert.Single(Shown<Button>(window), static b => b.DataContext is CardLink link && string.Equals(link.Label, "Open pull request 88", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public Task The_way_to_a_session_s_terminal_stands_in_the_row_of_its_name() => OnUi(() =>
    {
        var window = Show("12-session-chat", Closed);
        var terminal = Assert.Single(Shown<Button>(window), static b => Equals(b.Content, "Terminal"));
        var back = Assert.Single(Shown<Button>(window), static b => AutomationProperties.GetName(b)?.StartsWith("Back", StringComparison.Ordinal) == true);
        Assert.InRange(Top(terminal, window) - Top(back, window), -1, 1);
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_short_session_chat_stands_next_to_its_box(double width) => OnUi(() =>
    {
        var window = Show("12-session-chat", width);
        var last = Bubbles(window)[^1];
        var box = Assert.Single(Shown<TextBox>(window), static b => string.Equals(b.Name, "Message", StringComparison.Ordinal));
        Assert.InRange(Top(box, window) - Top(last, window) - last.Bounds.Height, 0, 60);
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task The_choices_come_first_and_the_box_waits_for_a_tap(double width) => OnUi(() =>
    {
        var window = Show("7b-needs-you-choices", width);
        if (width > 700)
        {
            Tab(window).Panes.Pick(Tab(window).Cards[1].Id);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Empty(Shown<TextBox>(window));
        var write = Assert.Single(Shown<Button>(window), static b => Equals(b.Content, "Write an answer"));
        var none = Assert.Single(AnswerButtons.Named(window, "None"));
        Assert.True(Top(write, window) >= Top(none, window) + none.Bounds.Height, "the box comes before a choice");

        Assert.True(write.Focus());
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        Settle();

        var box = Assert.Single(Shown<TextBox>(window));
        Assert.True(box.IsFocused, "the keyboard doesn't open");
        Assert.True(Top(box, window) >= Top(none, window) + none.Bounds.Height, "the box comes before a choice");
        window.Close();
    });

    [Fact]
    public Task A_question_says_who_asks_and_since_when_in_one_line() => OnUi(() =>
    {
        var window = Show("7b-needs-you-choices", Closed);
        var words = Shown<TextBlock>(window).Select(static t => t.Text).ToList();
        Assert.DoesNotContain("The workflow release asks.", words, StringComparer.Ordinal);
        Assert.Equal(2, words.Count(static t => t?.StartsWith("release · since ", StringComparison.Ordinal) == true));
        window.Close();
    });

    [Fact]
    public Task Answers_under_each_other_start_at_the_left_and_side_by_side_ones_stand_in_the_middle() => OnUi(() =>
    {
        var window = Show("7b-needs-you-choices", Closed);
        Assert.Equal(Avalonia.Media.TextAlignment.Center, Words("yes"));
        Assert.Equal(Avalonia.Media.TextAlignment.Left, Words("The test store"));
        window.Close();

        Avalonia.Media.TextAlignment Words(string name) =>
            Assert.Single(Assert.Single(AnswerButtons.Named(window, name)).GetVisualDescendants().OfType<TextBlock>()).TextAlignment;
    });

    [Fact]
    public Task The_filled_answer_has_the_light_words_of_every_filled_button() => OnUi(() =>
    {
        var window = Show("7-needs-you", Closed);
        var yes = Assert.Single(AnswerButtons.Named(window, "Approve"));
        Assert.Equal(yes.Foreground, Assert.Single(yes.GetVisualDescendants().OfType<TextBlock>()).Foreground);
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_card_s_question_has_its_answers_under_it(double width) => OnUi(() =>
    {
        var window = Show("6f-card-question", width);
        var answers = AnswerButtons.Named(window, "Go on", "Stop");
        Assert.Equal(2, answers.Count);
        Assert.DoesNotContain(Shown<Button>(window), static b => Equals(b.Content, "Answer in Needs You"));
        var move = Assert.Single(Shown<Button>(window), static b => Equals(b.Content, "Move to…"));
        var side = move.FindAncestorOfType<ScrollViewer>()!;
        Assert.All(answers, a => Assert.True(Top(a, window) + a.Bounds.Height <= Top(move, window), "Move to comes before an answer"));
        Assert.All(answers, a => Assert.True(Top(a, window) + a.Bounds.Height <= Top(side, window) + side.Bounds.Height, "an answer needs scrolling"));
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task Writing_an_answer_on_a_card_opens_its_box_and_the_card_stays(double width) => OnUi(() =>
    {
        var window = Show("6f-card-question", width);
        var write = Assert.Single(Shown<Button>(window), static b => Equals(b.Content, "Write an answer"));
        new ButtonAutomationPeer(write).Invoke();
        Settle();

        Assert.DoesNotContain(Shown<TextBlock>(window), static t => t.Text?.StartsWith("This card left", StringComparison.Ordinal) == true);
        Assert.True(Assert.Single(Shown<TextBox>(window), static b => string.Equals(b.Name, "Words", StringComparison.Ordinal)).IsFocused, "the keyboard doesn't open");
        window.Close();
    });

    // why: "Hide keyboard" stands at the row's right end while a message is typed
    [Theory]
    [InlineData("9-mate", Closed)]
    [InlineData("9-mate", Open)]
    [InlineData("12-session-chat", Closed)]
    [InlineData("12-session-chat", Open)]
    public Task Hide_keyboard_shares_its_place_with_no_other_button(string fixture, double width) => OnUi(() =>
    {
        var side = width > 700 ? default : new Thickness(0, 0, 85, 0);
        var window = Show(fixture, width + side.Right);
        Assert.True(Assert.Single(Shown<TextBox>(window), static b => b.Classes.Contains("compose")).Focus());
        Assert.Single(Shown<PhoneView>(window)).Fit(side, 270);
        Settle();

        var hide = Assert.Single(Shown<Button>(window), static b => string.Equals(AutomationProperties.GetName(b), "Hide keyboard", StringComparison.Ordinal));
        var row = Shown<Button>(window).Where(b => b.Opacity > 0 && Math.Abs(Top(b, window) - Top(hide, window)) < hide.Bounds.Height).ToList();
        foreach (var (one, other) in row.SelectMany((one, i) => row.Skip(i + 1).Select(other => (one, other))))
        {
            Assert.False(Place(one).Intersects(Place(other)), $"{Says(one)} at {Place(one)} lies on {Says(other)} at {Place(other)}");
        }

        window.Close();

        Rect Place(Button button) => new Rect(button.TranslatePoint(default, window)!.Value, button.Bounds.Size).Deflate(0.5);
        static string Says(Button button) => AutomationProperties.GetName(button) ?? button.Content?.ToString() ?? "a button";
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.65)]
    public Task A_session_s_name_ends_before_Hide_keyboard(double text) => OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var window = Show("12-session-chat", Closed);
            Assert.True(Assert.Single(Shown<TextBox>(window), static b => b.Classes.Contains("compose")).Focus());
            Assert.Single(Shown<PhoneView>(window)).Fit(default, 270);
            Settle();

            var hide = Assert.Single(Shown<Button>(window), static b => string.Equals(AutomationProperties.GetName(b), "Hide keyboard", StringComparison.Ordinal));
            var name = Assert.Single(Shown<TitleText>(window), static t => t.Classes.Contains("phone-title"));
            Assert.True(name.TranslatePoint(new Point(name.Bounds.Width, 0), window)!.Value.X <= hide.TranslatePoint(default, window)!.Value.X, "the name runs under the button");
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_ready_pull_request_merges_from_the_top_of_its_card_in_two_taps(double width) => OnUi(() =>
    {
        var window = Show("6m-card-lifecycle-steps", width);
        var merge = Assert.Single(Shown<Button>(window), static b => Equals(b.Content, "Merge…"));
        var side = merge.FindAncestorOfType<ScrollViewer>()!;
        Assert.Contains("primary", merge.Classes, StringComparer.Ordinal);
        Assert.InRange(Top(merge, side) + merge.Bounds.Height, 44, side.Bounds.Height);

        merge.Command!.Execute(merge.CommandParameter);
        Settle();

        var yes = Assert.Single(Shown<Button>(window), static b => b.DataContext is CardMergeSheet sheet && ReferenceEquals(b.Command, sheet.Merge));
        Assert.True(yes.IsEffectivelyEnabled);
        window.Close();
    });

    private static NeedsYouViewModel Tab(Window window) => (NeedsYouViewModel)Assert.Single(Shown<NeedsYouView>(window)).DataContext!;

    private static List<Border> Bubbles(Window window) =>
        [.. Shown<Border>(window).Where(static b => b.DataContext is ChatBubble && b.Classes.Contains("bubble"))];

    private static double Top(Visual control, Visual over) => control.TranslatePoint(default, over)!.Value.Y;

    private static List<T> Shown<T>(Visual root)
        where T : Visual => [.. root.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static void Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static Window Show(string fixture, double width)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = width > 700 ? 669 : 678, Content = view };
        window.Show();
        Settle();
        return window;
    }

    private static Task OnUi(Action test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DecisionsInPlaceTests).Assembly).Dispatch(test, TestContext.Current.CancellationToken);
}
