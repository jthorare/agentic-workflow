using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What VoiceOver calls the controls of each page (issue 7225): every button and box has a name, and no two on one page have the same.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenNamesTests
{
    [Theory]
    [InlineData("6-home", false, "Retry the order export when the bucket is slow, ")]
    [InlineData("6-home", true, "Retry the order export when the bucket is slow, ")]
    [InlineData("6b-boards-left-behind", false, "Retry the order export when the bucket is slow, ")]
    [InlineData("6b-boards-refused", false, "Retry the order export when the bucket is slow, ")]
    public Task Every_control_of_Boards_has_a_name_of_its_own(string fixture, bool open, string expected) => Walk(fixture, open, expected);

    [Theory]
    [InlineData("6c-card", "Reply to the agent")]
    [InlineData("6e-card-uncertain", "Not yet")]
    [InlineData("6f-card-question", "Back to In Progress")]
    [InlineData("6k-card-reply-waits", "Take back, message 1")]
    [InlineData("6m-card-reply-kept", "Dismiss")]
    [InlineData("6n-card-reply-others", "Take back: Rebase on main first")]
    public Task Every_control_of_a_cards_page_has_a_name_of_its_own(string fixture, string expected) => Walk(fixture, open: false, expected);

    [Theory]
    [InlineData("7-needs-you", false, "Approve, Approve push to main?")]
    [InlineData("7b-needs-you-choices", false, "yes, Ship the release today?")]
    [InlineData("7b-needs-you-choices", true, "yes, Ship the release today?")]
    [InlineData("7c-needs-you-not-sent", false, "Approve, Approve push to main?")]
    [InlineData("7d-needs-you-refused", false, "yes, Ship the release today?")]
    [InlineData("7e-needs-you-changed", false, "Send answer, Which store gets the fix first?")]
    public Task Every_control_of_Needs_You_has_a_name_of_its_own(string fixture, bool open, string expected) => Walk(fixture, open, expected);

    [Theory]
    [InlineData("9-mate", "Message Mate")]
    [InlineData("9b-mate-restart", "Keep it")]
    [InlineData("9e-mate-asks", "Open terminal")]
    [InlineData("9f-mate-not-arrived", "Try again, and close the old branch")]
    [InlineData("9k-mate-long-message", "Show all, ")]
    public Task Every_control_of_the_chat_has_a_name_of_its_own(string fixture, string expected) => Walk(fixture, open: false, expected);

    [Theory]
    [InlineData("Ship the release?", "Ship the fix?")]
    [InlineData("Ship the release?", "Ship the release?")]
    [InlineData("Move every reader of the customer table to the new address column and then drop the old one", "Move every reader of the customer table to the new address column and then drop the new one")]
    public Task Two_questions_with_the_same_answers_are_told_apart(string first, string second) => OnUi(async () =>
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{Asked("12", first)}},{{Asked("13", second)}}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();

        var window = Show(new NeedsYouView { DataContext = tab }, 381, 678);

        Assert.All(AssertNamed(window), static name => Assert.True(name.Length <= 90, name));
        window.Close();
    });

    [Fact]
    public void Two_messages_that_start_alike_have_buttons_of_their_own()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var lines = new ChatLines(clock, SessionWords.Subject);
        var text = new string('a', 60);
        lines.Hold(ChatBubble.Mine("1", text + "1", clock, static _ => Task.CompletedTask));
        lines.Hold(ChatBubble.Mine("2", text + "2", clock, static _ => Task.CompletedTask));

        Assert.NotEqual(lines.Open[0].RetryName, lines.Open[1].RetryName);
    }

    [Fact]
    public void A_messages_start_is_worked_out_once_and_from_a_line_cut_short()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);

        // one letter as a person sees it, a thousand characters long
        var bubble = ChatBubble.Mine("1", "a" + new string('\u0301', 1000), clock, static _ => Task.CompletedTask);

        var opening = bubble.Opening;

        Assert.Same(opening, bubble.Opening);
        Assert.InRange(opening.Length, 1, 400);
    }

    [Fact]
    public async Task A_card_replaced_while_a_finger_holds_the_list_is_numbered_when_it_is_drawn()
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
        var (first, second) = (Asked("12", "Ship the release?"), Asked("13", "Ship the release?"));
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{first}},{{second}}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();
        tab.Hold(on: true);
        sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{first}},{{second.Replace("\"no\"", "\"later\"", StringComparison.Ordinal)}}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();

        tab.Hold(on: false);

        Assert.Equal(["Ship the release?, 1", "Ship the release?, 2"], tab.Cards.Select(static c => c.About.Text), StringComparer.Ordinal);
    }

    [Fact]
    public Task A_tab_that_changes_its_name_says_so() => OnUi(() =>
    {
        var tab = new TabButton();
        AutomationProperties.SetName(tab, "Boards, selected");
        var window = Show(tab, 381, 678);
        var said = new List<object?>();
        ControlAutomationPeer.CreatePeerForElement(tab).PropertyChanged += (_, e) => said.Add(e.NewValue);

        AutomationProperties.SetName(tab, "Boards");

        Assert.Contains("Boards", said);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_picked_tab_is_said_as_selected() => OnUi(() =>
    {
        var window = Page("6-home", open: false);

        var tabs = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("tab"));

        Assert.Single(tabs, static b => AutomationProperties.GetName(b)?.EndsWith(", selected", StringComparison.Ordinal) == true);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Your_own_message_in_the_chat_says_it_is_yours() => OnUi(() =>
    {
        var window = Page("9-mate", open: false);

        var said = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible)
            .Select(static t => ControlAutomationPeer.CreatePeerForElement(t).GetName());

        Assert.Contains(said, static name => name?.EndsWith(", is yours", StringComparison.Ordinal) == true);
        window.Close();
        return Task.CompletedTask;
    });

    private static string Asked(string occurrence, string title) =>
        $$"""{"id":"question:release@3:{{occurrence}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"{{title}}","reason":"The workflow release asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":["yes","no"]}""";

    // why: the tabs alone would pass the walk, so each page also has to show one name of its own
    private static Task Walk(string fixture, bool open, string expected) => OnUi(() =>
    {
        var window = Page(fixture, open);

        Assert.Contains(AssertNamed(window), name => name.StartsWith(expected, StringComparison.Ordinal));
        window.Close();
        return Task.CompletedTask;
    });

    // Buttons (the tabs and an expander's header too) and boxes; a scroll bar's own parts are the system's.
    private static List<string> AssertNamed(Window window)
    {
        var names = window.GetVisualDescendants().OfType<Control>()
            .Where(static c => c is Button or TextBox && c.IsEffectivelyVisible && c.FindAncestorOfType<ScrollBar>() is null)
            .Select(static c => ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? string.Empty)
            .ToList();

        Assert.NotEmpty(names);
        Assert.DoesNotContain(names, string.IsNullOrWhiteSpace);
        Assert.Empty(names.GroupBy(static n => n, StringComparer.Ordinal).Where(static g => g.Count() > 1).Select(static g => g.Key));
        return names;
    }

    private static Window Page(string fixture, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        return Show(view, open ? 866 : 381, open ? 669 : 678);
    }

    private static Window Show(Control content, double width, double height)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task OnUi(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenNamesTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);
}
