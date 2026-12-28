using System.Net;
using Avalonia.Headless;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Storage;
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

    private const string Detail = "GET /sindri/board-cards/card_1";

    private readonly CannedSindri _sindri = new();
    private BoardsViewModel? _tab;
    private readonly TempFolder _folder = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<PhonePage> _shown = [];
    private readonly HttpClient _http;

    public CardWayInTests()
    {
        _http = new HttpClient(_sindri);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"none"}}""");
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

        var card = await Open(Run("L1"));

        Assert.Equal((new WallTarget("claude-code", "abc"), "Open chat"), (card.Session, card.OpenLabel));
    });

    [Fact]
    public Task A_run_s_session_that_Sindri_does_not_list_keeps_its_terminal() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", launch: "L2"));

        var card = await Open(Run("L1"));

        Assert.Equal((new WallTarget("claude-code", "snd-L1"), "Open terminal"), (card.Session, card.OpenLabel));
        await card.OpenTerminal.Run();
        AssertPage(Assert.Single(_shown), chat: false);
    });

    // why: an agent that another one started inherits the launch, and runs in the same terminal
    [Fact]
    public Task An_agent_that_the_run_s_agent_started_is_not_opened_in_its_place() => OnUi(async () =>
    {
        Lists(Session("codex", "nested", "L1", started: "2026-01-01T00:05:00Z"), Session("claude-code", "own", "L1"));

        var card = await Open(Run("L1"));

        Assert.Equal(new WallTarget("claude-code", "own"), card.Session);
    });

    [Fact]
    public Task A_session_of_the_launch_in_another_terminal_is_not_the_launch_s_own() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", "L1", tmux: "elsewhere"));

        var card = await Open(Run("L1"));

        Assert.Equal((new WallTarget("claude-code", "snd-L1"), "Open terminal"), (card.Session, card.OpenLabel));
    });

    // why: a name made from the process goes away when the agent tells its own
    [Fact]
    public Task A_session_without_its_own_id_yet_keeps_the_terminal() => OnUi(async () =>
    {
        Lists(Session("codex", "pid-12-34", "L1", idKnown: false));

        var card = await Open(Run("L1"));

        Assert.Equal((new WallTarget("claude-code", "snd-L1"), "Open terminal"), (card.Session, card.OpenLabel));
    });

    [Fact]
    public Task A_linked_session_without_its_own_id_yet_has_a_terminal_alone() => OnUi(async () =>
    {
        Lists(Session("codex", "pid-12-34", launch: null, idKnown: false));

        var card = await Open("\"sessions\":[\"codex/pid-12-34\"]");

        Assert.Equal("Open terminal", card.OpenLabel);
    });

    // why: the box writes to the seat's agent, so the button opens the same one
    [Fact]
    public Task The_seat_s_agent_opens_and_not_a_linked_one() => OnUi(async () =>
    {
        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"none"},"agent":{"generation":1,"occupant":"mate","state":"working","route":"wake","resumable":true,"queued":0,"waiting":[],"session":"claude-code/snd-L2"}}""");
        Lists(Session("claude-code", "a", launch: null), Session("codex", "b", "L2"));

        var card = await Open("\"sessions\":[\"claude-code/a\"]");

        Assert.Equal(new WallTarget("codex", "b"), card.Session);
    });

    [Fact]
    public Task One_failed_list_read_keeps_the_chat() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", "L1"));
        var card = await Open(Run("L1"));

        _sindri.Drop("GET /sindri/sessions");
        await Again();

        Assert.Equal((new WallTarget("claude-code", "abc"), "Open chat"), (card.Session, card.OpenLabel));
    });

    [Fact]
    public Task A_late_answer_does_not_bring_an_old_launch_back() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", "L1"), Session("claude-code", "def", "L2"));
        var card = await Open(Run("L1"));
        var hold = _sindri.Hold("GET /sindri/sessions");
        await _tab!.Panes.Back.Run();
        _tab.Panes.Pick("card_1");
        var late = _tab.Reading;

        Board(Run("L2"));
        await _tab.Load();
        Assert.NotEqual(new WallTarget("claude-code", "abc"), card.Session);
        hold.SetResult();
        await late;
        await _tab.Reading;

        Assert.NotEqual(new WallTarget("claude-code", "abc"), card.Session);
        await Again();
        Assert.Equal(new WallTarget("claude-code", "def"), card.Session);
    });

    [Fact]
    public Task A_card_s_typed_reply_is_there_at_the_next_start_and_goes_with_the_computer() => OnUi(async () =>
    {
        Lists(Session("claude-code", "abc", "L1"));
        (await Open(Run("L1"))).Talk!.Draft = "Ship it";

        Assert.Equal("Ship it", (await Open(Run("L1"))).Talk!.Draft);
        ChatFile.Forget(_folder.Path, "studio");
        Assert.Empty(Kept());
    });

    // why: the computer was removed while a send was out: its answer must not write the file back
    [Fact]
    public Task A_refusal_that_ends_after_the_tabs_were_dropped_writes_nothing() => OnUi(async () =>
    {
        var card = await Typed("Ship it");
        _sindri.On(SeatJson.Reply, SeatJson.Refusal("SND-WAKE-006", kept: false), HttpStatusCode.Conflict);
        var hold = _sindri.Hold(SeatJson.Reply);
        var sending = card.Talk!.Send.Run();

        Drop(_tab!);
        ChatFile.Forget(_folder.Path, "studio");
        hold.SetResult();
        await sending;

        Assert.Empty(Kept());
    });

    // why: after A, B, A the old tab's answer would delete what the new tab keeps
    [Fact]
    public Task An_old_tab_s_answer_leaves_the_new_tab_s_text_alone() => OnUi(async () =>
    {
        var old = await Typed("Ship it");
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");
        var hold = _sindri.Hold(SeatJson.Reply);
        var sending = old.Talk!.Send.Run();
        Drop(_tab!);
        (await Typed("Next")).Talk!.Draft = "Next";

        hold.SetResult();
        await sending;

        Assert.Equal("Next", (await Open(Run("L1"))).Talk!.Draft);
    });

    private async Task<PhoneBoardCard> Typed(string text)
    {
        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"terminal","target":"t1"}}""");
        var card = await Open(Run("L1"));
        await card.Talk!.Read();
        card.Talk.Draft = text;
        return card;
    }

    private static void Drop(BoardsViewModel tab) => new HomeViewModel(
        new Computer(ComputerId.Create("studio").Value, "studio", "studio.local", "dev"),
        static () => Task.CompletedTask,
        static () => { },
        _ => [new PhonePage("Boards", tab, static () => new object())]).Drop();

    private string[] Kept() => Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories);

    private static string Run(string launch) => $$""" "latestRun":{"runId":"b@1:1","workflow":"b","status":"running","launchSession":"claude-code/snd-{{launch}}"}""";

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

    private static string Session(string provider, string id, string? launch, bool idKnown = true, string? tmux = null, string started = "2026-01-01T00:00:00Z")
    {
        var known = idKnown ? "true" : "false";
        var host = tmux ?? (launch is null ? null : "snd-" + launch);
        return $$"""{"ref":"{{provider}}/{{id}}","provider":"{{provider}}","providerLabel":"Agent","id":"{{id}}","idKnown":{{known}},"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":"sindri","attachedClients":0,"terminal":null,"session":{{Quoted(host)}},"pane":null,"socket":null},"lane":null,"launchId":{{Quoted(launch)}},"startedAt":"{{started}}","since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":null,"pid":null}""";
    }

    private static string Quoted(string? text) => text is null ? "null" : $"\"{text}\"";

    private void Lists(params string[] sessions) => _sindri.On(
        "GET /sindri/sessions",
        $$"""{"sessions":[{{string.Join(',', sessions)}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");

    private void Board(string more) =>
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":1},{{{more}}}}],"prOnly":[],"leftBehind":0}}""");

    private async Task Again()
    {
        await _tab!.Panes.Back.Run();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;
    }

    private async Task<PhoneBoardCard> Open(string more)
    {
        Board(more);
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create("studio").Value, "studio", "studio.local", "dev");
        var context = new PhoneTabContext(computer, RemoteSindri.Client(_http, secrets, computer.Id, _clock), static () => RemoteSindri.Address(1), new FakeAppLock(), secrets, _clock, _shown.Add)
        {
            ChatFolder = _folder.Path,
        };
        _tab = Assert.IsType<BoardsViewModel>(PhoneTabs.All.Single(static t => string.Equals(t.Label, "Boards", StringComparison.Ordinal)).Make(context));
        await _tab.Load();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;
        return Assert.Single(_tab.Cards);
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
