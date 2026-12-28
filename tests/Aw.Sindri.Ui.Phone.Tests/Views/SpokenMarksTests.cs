using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A text marked as a live region is spoken when it changes: Avalonia on iOS reads no such mark.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenMarksTests
{
    [Fact]
    public Task A_change_is_spoken_and_an_assertive_one_goes_first() => OnUi(shown =>
    {
        shown.Open();

        shown.Polite.Text = "Reconnecting";
        shown.Urgent.Text = "Not sent";
        shown.Look();

        Assert.Equal([("Not sent", true), ("Reconnecting", false)], shown.Said);
    });

    [Fact]
    public Task A_text_that_comes_into_view_with_its_words_is_spoken() => OnUi(shown =>
    {
        shown.Polite.IsVisible = false;
        shown.Polite.Text = "The agent is asking";
        shown.Open();

        shown.Polite.IsVisible = true;
        shown.Look();

        Assert.Equal([("The agent is asking", false)], shown.Said);
    });

    [Fact]
    public Task Nothing_is_spoken_while_a_page_is_only_opened() => OnUi(shown =>
    {
        shown.Look();
        shown.Polite.Text = "Loading";
        shown.Look();

        // why: a page that was away and comes back is opened again
        shown.Open();
        shown.Page.IsVisible = false;
        shown.Look();
        shown.Polite.Text = "Ready";
        shown.Page.IsVisible = true;
        shown.Look();

        Assert.Empty(shown.Said);
    });

    [Fact]
    public Task The_same_words_are_not_repeated_for_a_short_time() => OnUi(shown =>
    {
        shown.Open();
        foreach (var words in new[] { "Working", "", "Working" })
        {
            shown.Polite.Text = words;
            shown.Look();
        }

        Assert.Single(shown.Said);
        shown.Polite.Text = "";
        shown.Look();
        shown.Clock.Advance(TimeSpan.FromSeconds(10));
        shown.Polite.Text = "Working";
        shown.Look();

        Assert.Equal(2, shown.Said.Count);
    });

    // why: a list that is read again makes its rows anew, and they say what they said
    [Fact]
    public Task A_row_made_anew_with_the_same_words_stays_quiet() => OnUi(shown =>
    {
        shown.Open();
        shown.Polite.Text = "Waits for the agent";
        shown.Look();
        shown.Clock.Advance(TimeSpan.FromSeconds(10));
        var again = Marked(AutomationLiveSetting.Polite);
        again.Text = shown.Polite.Text;

        shown.Rows.Children.Remove(shown.Polite);
        shown.Rows.Children.Add(again);
        shown.Look();

        Assert.Single(shown.Said);
    });

    [Fact]
    public Task Hidden_far_off_and_unmarked_texts_are_not_spoken() => OnUi(shown =>
    {
        var plain = new TextBlock();
        var far = Marked(AutomationLiveSetting.Polite);
        far.Margin = new(0, 5000, 0, 0);
        shown.Rows.Children.Add(plain);
        shown.Rows.Children.Add(far);
        shown.Polite.IsVisible = false;
        shown.Open();

        (plain.Text, far.Text, shown.Polite.Text) = ("plain", "far", "hidden");
        shown.Look();

        Assert.Empty(shown.Said);
    });

    [Fact]
    public Task Nothing_is_spoken_behind_the_cover_and_nothing_of_it_after() => OnUi(shown =>
    {
        shown.Open();

        shown.Covered = true;
        shown.Polite.Text = "A reply came";
        shown.Look();
        shown.Covered = false;
        shown.Look();

        Assert.Empty(shown.Said);
    });

    // why: what the chat says after a press and what a mark says of the same are one thing to hear
    [Fact]
    public Task Words_that_were_said_directly_are_not_said_again_by_a_mark() => OnUi(shown =>
    {
        shown.Open();

        shown.Voice.Say("Couldn't load", urgent: false);
        shown.Polite.Text = "Couldn't load";
        shown.Look();

        Assert.Single(shown.Said);
    });

    [Fact]
    public Task The_app_view_speaks_its_marks() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenMarksTests).Assembly).Dispatch(
        () =>
        {
            var rig = new PhoneRig();
            var view = new PhoneView { DataContext = rig.App };
            var window = new Window { Width = 381, Height = 600, Content = view };
            window.Show();
            var text = Marked(AutomationLiveSetting.Polite);
            view.Slot.Content = new UserControl { Content = text };
            Dispatcher.UIThread.RunJobs();
            rig.Clock.Advance(TimeSpan.FromSeconds(2));

            text.Text = "Reconnecting";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([("Reconnecting", false)], rig.System.Announced);
            window.Close();
        },
        TestContext.Current.CancellationToken);

    // why: the second press of a button that fails again is an answer of its own, and must not be silent
    [Fact]
    public Task A_pressed_answer_is_spoken_every_time_and_the_mark_of_it_is_not() => OnUi(shown =>
    {
        shown.Open();

        shown.Voice.Say("Couldn't load", urgent: false);
        shown.Voice.Say("Couldn't load", urgent: false);
        shown.Polite.Text = "Couldn't load";
        shown.Look();

        Assert.Equal(2, shown.Said.Count);
    });

    [Fact]
    public Task An_error_that_comes_while_a_page_opens_is_spoken_when_it_still_stands() => OnUi(shown =>
    {
        shown.Look();
        shown.Urgent.Text = "Not sent";
        shown.Look();
        Assert.Empty(shown.Said);

        shown.Clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([("Not sent", true)], shown.Said);
    });

    [Fact]
    public Task An_error_that_is_gone_before_the_page_has_opened_is_not_spoken() => OnUi(shown =>
    {
        shown.Look();
        shown.Urgent.Text = "Not sent";
        shown.Look();
        shown.Urgent.Text = "";
        shown.Look();

        shown.Clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(shown.Said);
    });

    // why: picking a card shows the refusal it already had; the person only opened it
    [Fact]
    public Task A_text_that_speaks_changes_only_is_quiet_when_it_comes_with_its_words() => OnUi(shown =>
    {
        shown.Open();
        var old = Marked(AutomationLiveSetting.Assertive);
        old.Classes.Add("on-change");
        old.Text = "Refused";
        shown.Rows.Children.Add(old);
        shown.Look();
        Assert.Empty(shown.Said);

        old.Text = "Refused again";
        shown.Look();

        Assert.Equal([("Refused again", true)], shown.Said);
    });

    [Fact]
    public Task The_refusals_of_a_card_speak_changes_only() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenMarksTests).Assembly).Dispatch(
        () =>
        {
            var card = Assert.IsAssignableFrom<IDataTemplate>(new NeedsYouView().Resources["Card"]).Build(null);

            var marked = card!.GetLogicalDescendants().OfType<TextBlock>()
                .Where(static text => AutomationProperties.GetLiveSetting(text) != AutomationLiveSetting.Off).ToList();

            Assert.Equal(2, marked.Count);
            Assert.All(marked, static text => Assert.Contains("on-change", text.Classes));
        },
        TestContext.Current.CancellationToken);

    private static TextBlock Marked(AutomationLiveSetting live)
    {
        var text = new TextBlock();
        AutomationProperties.SetLiveSetting(text, live);
        return text;
    }

    private static Task OnUi(Action<Shown> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenMarksTests).Assembly).Dispatch(
        () =>
        {
            using var shown = new Shown();
            body(shown);
        },
        TestContext.Current.CancellationToken);

    // one page with a polite and an assertive text
    private sealed class Shown : IDisposable
    {
        private readonly Window _window;
        private readonly SpokenMarks _marks;

        internal Shown()
        {
            Rows = new StackPanel { Children = { Polite, Urgent } };
            Page = new UserControl { Content = Rows };
            var view = new Panel { Children = { Page } };
            _window = new Window { Width = 381, Height = 600, Content = view };
            _window.Show();
            Voice = new PhoneVoice((words, interrupts) => Said.Add((words, interrupts)), Clock);
            _marks = new SpokenMarks(view, Voice, () => Covered);
        }

        internal TextBlock Polite { get; } = Marked(AutomationLiveSetting.Polite);

        internal TextBlock Urgent { get; } = Marked(AutomationLiveSetting.Assertive);

        internal StackPanel Rows { get; }

        internal UserControl Page { get; }

        internal PhoneVoice Voice { get; }

        internal FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

        internal List<(string Words, bool Interrupts)> Said { get; } = [];

        internal bool Covered { get; set; }

        internal void Look()
        {
            Dispatcher.UIThread.RunJobs();
            _marks.Look();
        }

        // the page has been up for a while
        internal void Open()
        {
            Look();
            Clock.Advance(TimeSpan.FromSeconds(2));
        }

        public void Dispose() => _window.Close();
    }
}
