using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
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

    private static async Task<NeedsYouViewModel> Read(string kind, string? session, List<(string Title, string Provider, string Id)> opened)
    {
        var sindri = new CannedSindri();
        var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock)
        {
            ShowChat = (title, target) => opened.Add((title, target.Provider, target.Id)),
        };
        var named = session is null ? string.Empty : $",\"session\":\"{session}\"";
        sindri.On(
            "GET /sindri/needs-you",
            $$"""{"rows":[{"id":"agent-asks:crd-1","kind":"{{kind}}","label":"agent","subject":null,"item":null,"title":"Print the list","reason":"The agent asked you a question.","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":null,"primaryAction":null,"actions":[],"cli":"x","open":{"route":"card/brd-1/crd-1","label":"Answer in its terminal"{{named}}}}],"empty":null,"asOf":{{AsOf}}}""");
        await tab.Load();
        return tab;
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NeedsYouChatTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);
}
