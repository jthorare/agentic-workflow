using Avalonia.Headless;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>The way from a card to the page of the agent that runs for it (issue 6763).</summary>
[Lane(TestLane.Integration)]
public sealed class CardWayInTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly TempFolder _folder = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<PhonePage> _shown = [];
    private readonly HttpClient _http;

    public CardWayInTests()
    {
        _http = new HttpClient(_sindri);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"none"}}""");
    }

    [Theory]
    [InlineData("claude-code", "abc", "Open chat")]
    [InlineData("codex", "abc", "Open chat")]
    [InlineData("cursor", "abc", "Open terminal")]
    public Task A_listed_session_opens_the_page_it_has(string provider, string id, string label) => OnUi(async () =>
    {
        Lists(Session(provider, id, launch: null));
        var card = await Open($"\"sessions\":[\"{provider}/{id}\"]");

        Assert.Equal(label, card.OpenLabel);
        await card.OpenTerminal.Run();

        var page = Assert.Single(_shown);
        Assert.Equal("Fix the thing", page.Label);
        AssertPage(page, chat: string.Equals(label, "Open chat", StringComparison.Ordinal));
    });

    // why: a run names its session by the launch, and the chat route knows only the name Sindri lists
    [Fact]
    public Task A_run_s_session_is_named_as_Sindri_lists_it() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", launch: "L1"));

        var card = await Open(""" "latestRun":{"runId":"b@1:1","workflow":"b","status":"running","launchSession":"claude-code/snd-L1"}""");

        Assert.Equal((new WallTarget("claude-code", "abc"), "Open chat"), (card.Session, card.OpenLabel));
    });

    [Fact]
    public Task A_run_s_session_that_Sindri_does_not_list_keeps_its_terminal() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", launch: "L2"));

        var card = await Open(""" "latestRun":{"runId":"b@1:1","workflow":"b","status":"running","launchSession":"claude-code/snd-L1"}""");

        Assert.Equal((new WallTarget("claude-code", "snd-L1"), "Open terminal"), (card.Session, card.OpenLabel));
        await card.OpenTerminal.Run();
        AssertPage(Assert.Single(_shown), chat: false);
    });

    private static void AssertPage(PhonePage page, bool chat)
    {
        if (chat)
        {
            Assert.IsType<SessionTab>(page.Model).Dispose();
            _ = Assert.IsType<SessionPageView>(page.View());
        }
        else
        {
            _ = Assert.IsType<TerminalSheet>(page.Model);
        }
    }

    private static string Session(string provider, string id, string? launch) =>
        $$"""{"ref":"{{provider}}/{{id}}","provider":"{{provider}}","providerLabel":"Agent","id":"{{id}}","idKnown":true,"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":{{(launch is null ? "null" : $"\"{launch}\"")}},"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":null,"pid":null}""";

    private void Lists(string session) =>
        _sindri.On("GET /sindri/sessions", $$"""{"sessions":[{{session}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");

    private async Task<PhoneBoardCard> Open(string more)
    {
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":1},{{{more}}}}],"prOnly":[],"leftBehind":0}}""");
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create("studio").Value, "studio", "studio.local", "dev");
        var context = new PhoneTabContext(computer, RemoteSindri.Client(_http, secrets, computer.Id, _clock), static () => RemoteSindri.Address(1), new FakeAppLock(), secrets, _clock, _shown.Add)
        {
            ChatFolder = _folder.Path,
        };
        var tab = Assert.IsType<BoardsViewModel>(PhoneTabs.All.Single(static t => string.Equals(t.Label, "Boards", StringComparison.Ordinal)).Make(context));
        await tab.Load();
        tab.Panes.Pick("card_1");
        await tab.Reading;
        return Assert.Single(tab.Cards);
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardWayInTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
        _folder.Dispose();
    }
}
