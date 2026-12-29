using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A row of an agent that asks has a button to the chat with that session, when the row names one (issue 7040).</summary>
[Trait("Lane", "integration")]
public sealed class NeedsYouChatTests
{
    private const double Open = 866;
    private const double Closed = 381;
    private const string Name = "Chat with Print the list";
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    public static MatrixTheoryData<double, double> Poses => new([Closed, Open], [1, 1.5]);

    [Theory]
    [MemberData(nameof(Poses))]
    public Task The_button_is_on_the_page_and_opens_the_named_session(double width, double text) => OnUi(async () =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var opened = new List<(string Title, string Provider, string Id)>();
            var tab = await Read("agent-asks", "claude-code/ses_1", opened);
            var view = new PhoneView();
            view.Slot.Content = new NeedsYouView { DataContext = tab };
            var window = new Window { Width = width, Height = width < 700 ? 678 : 669, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            foreach (var row in window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("row")).ToList())
            {
                row.Command!.Execute(row.CommandParameter);
                Dispatcher.UIThread.RunJobs();
            }

            var button = window.GetVisualDescendants().OfType<Button>()
                .Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), Name, StringComparison.Ordinal));
            var right = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;
            Assert.True(button.Bounds.Width >= 44 && button.Bounds.Height >= 44 && right <= width, $"{button.Bounds} ends at {right}");
            button.Command!.Execute(button.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([("Print the list", "claude-code", "ses_1")], opened);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    // why: a Sindri from before the field, a name no chat route finds, an agent whose talk Sindri can't read, and a row that is about no asking agent
    [Theory]
    [InlineData("agent-asks", null)]
    [InlineData("agent-asks", "claude-code/pid-42")]
    [InlineData("agent-asks", "claude-code/snd-lch_1")]
    [InlineData("agent-asks", "cursor/ses_1")]
    [InlineData("run-failed", "claude-code/ses_1")]
    public Task A_row_without_a_session_to_talk_to_has_no_button(string kind, string? session) => OnUi(async () =>
    {
        var tab = await Read(kind, session, []);

        Assert.Null(Assert.Single(tab.Cards).Chat);
    });

    [Fact]
    public Task With_the_button_the_row_points_to_the_chat_above() => OnUi(async () =>
    {
        var with = await Read("agent-asks", "claude-code/ses_1", []);
        var without = await Read("agent-asks", session: null, []);

        Assert.Equal(
            "Only the agent's terminal takes this answer. Open the chat above, its terminal is there too, or answer on the computer.",
            Assert.Single(with.Cards).Elsewhere);
        Assert.Equal(
            "Only the agent's terminal takes this answer. Open this card on Boards and tap Open terminal, or answer on the computer.",
            Assert.Single(without.Cards).Elsewhere);
    });

    // why: the words of the row stay the same when another agent has now waited longest
    [Fact]
    public Task A_row_that_names_another_session_opens_that_one() => OnUi(async () =>
    {
        var opened = new List<(string Title, string Provider, string Id)>();
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var tab = new NeedsYouViewModel(Client(http), static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch))
        {
            ShowChat = (title, target) => opened.Add((title, target.Provider, target.Id)),
        };
        Waiting(sindri, "agent-asks", "claude-code/ses_1");
        await tab.Load();
        Waiting(sindri, "agent-asks", "codex/ses_2");
        await tab.Load();

        Assert.Single(tab.Cards).Chat!.Execute(parameter: null);

        Assert.Equal([("Print the list", "codex", "ses_2")], opened);
    });

    // why: the tab as the app makes it, so a tab made without the way to the chat is seen
    [Fact]
    public Task The_apps_own_tab_opens_the_session_page_over_the_tabs() => OnUi(async () =>
    {
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var shown = new List<PhonePage>();
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create("studio").Value, "studio", "studio.local", "dev");
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var context = new PhoneTabContext(computer, RemoteSindri.Client(http, secrets, computer.Id, clock), static () => RemoteSindri.Address(5000), new FakeAppLock(), secrets, clock, shown.Add);
        var tab = Assert.IsType<NeedsYouViewModel>(PhoneTabs.All.Single(static k => string.Equals(k.Label, "Needs You", StringComparison.Ordinal)).Make(context));
        Waiting(sindri, "agent-asks", "claude-code/ses_1");
        await tab.Load();

        Assert.Single(tab.Cards).Chat!.Execute(parameter: null);

        var page = Assert.Single(shown);
        Assert.Equal("Print the list", page.Label);
        _ = Assert.IsType<SessionTab>(page.Model);
    });

    private static async Task<NeedsYouViewModel> Read(string kind, string? session, List<(string Title, string Provider, string Id)> opened)
    {
        var sindri = new CannedSindri();
        var tab = new NeedsYouViewModel(Client(new HttpClient(sindri)), static () => RemoteSindri.Address(5000), new FakeAppLock(), new FakeTimeProvider(KnownInstants.Epoch))
        {
            ShowChat = (title, target) => opened.Add((title, target.Provider, target.Id)),
        };
        Waiting(sindri, kind, session);
        await tab.Load();
        return tab;
    }

    private static SindriApiClient Client(HttpClient http) => RemoteSindri.Client(
        http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));

    private static void Waiting(CannedSindri sindri, string kind, string? session)
    {
        var named = session is null ? string.Empty : $",\"session\":\"{session}\"";
        sindri.On(
            "GET /sindri/needs-you",
            $$$"""{"rows":[{"id":"agent-asks:crd-1","kind":"{{{kind}}}","label":"agent","subject":null,"item":null,"title":"Print the list","reason":"The agent asked you a question.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":null,"actions":[],"cli":"x","open":{"route":"card/brd-1/crd-1","label":"Answer in its terminal"{{{named}}}}}],"empty":null,"asOf":{{{AsOf}}}}""");
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouChatTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);
}
