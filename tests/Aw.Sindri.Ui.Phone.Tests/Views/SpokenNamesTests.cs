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
    [InlineData("6-home", false)]
    [InlineData("6-home", true)]
    [InlineData("6b-boards-left-behind", false)]
    [InlineData("6b-boards-refused", false)]
    public Task Every_control_of_Boards_has_a_name_of_its_own(string fixture, bool open) => Walk(fixture, open);

    [Theory]
    [InlineData("6c-card")]
    [InlineData("6e-card-uncertain")]
    [InlineData("6f-card-question")]
    [InlineData("6k-card-reply-waits")]
    [InlineData("6m-card-reply-kept")]
    [InlineData("6n-card-reply-others")]
    public Task Every_control_of_a_cards_page_has_a_name_of_its_own(string fixture) => Walk(fixture, open: false);

    [Theory]
    [InlineData("7-needs-you", false)]
    [InlineData("7b-needs-you-choices", false)]
    [InlineData("7b-needs-you-choices", true)]
    [InlineData("7c-needs-you-not-sent", false)]
    [InlineData("7d-needs-you-refused", false)]
    [InlineData("7e-needs-you-changed", false)]
    public Task Every_control_of_Needs_You_has_a_name_of_its_own(string fixture, bool open) => Walk(fixture, open);

    [Theory]
    [InlineData("9-mate")]
    [InlineData("9b-mate-restart")]
    [InlineData("9e-mate-asks")]
    [InlineData("9f-mate-not-arrived")]
    [InlineData("9k-mate-long-message")]
    public Task Every_control_of_the_chat_has_a_name_of_its_own(string fixture) => Walk(fixture, open: false);

    [Fact]
    public Task Two_questions_with_the_same_answers_are_told_apart() => OnUi(async () =>
    {
        using var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
        sindri.On("GET /sindri/decisions", $$"""{"decisions":[],"empty":null,"asOf":{{AsOf}}}""");
        sindri.On("GET /sindri/needs-you", $$"""{"rows":[{{Asked("12", "Ship the release?")}},{{Asked("13", "Ship the fix?")}}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();

        var window = Show(new NeedsYouView { DataContext = tab }, 381, 678);

        AssertNamed(window);
        window.Close();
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

        Assert.Contains(said, static name => name?.StartsWith("You, ", StringComparison.Ordinal) == true);
        window.Close();
        return Task.CompletedTask;
    });

    private static string Asked(string occurrence, string title) =>
        $$"""{"id":"question:release@3:{{occurrence}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"{{title}}","reason":"The workflow release asks.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":["yes","no"]}""";

    private static Task Walk(string fixture, bool open) => OnUi(() =>
    {
        var window = Page(fixture, open);

        AssertNamed(window);
        window.Close();
        return Task.CompletedTask;
    });

    // Buttons (the tabs and an expander's header too) and boxes; a scroll bar's own parts are the system's.
    private static void AssertNamed(Window window)
    {
        var names = window.GetVisualDescendants().OfType<Control>()
            .Where(static c => c is Button or TextBox && c.IsEffectivelyVisible && c.FindAncestorOfType<ScrollBar>() is null)
            .Select(static c => ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? string.Empty)
            .ToList();

        Assert.NotEmpty(names);
        Assert.DoesNotContain(names, string.IsNullOrWhiteSpace);
        Assert.Empty(names.GroupBy(static n => n, StringComparer.Ordinal).Where(static g => g.Count() > 1).Select(static g => g.Key));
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
