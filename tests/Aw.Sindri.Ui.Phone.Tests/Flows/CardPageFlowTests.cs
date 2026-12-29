using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What a card's page offers: its web pages, its agent's terminal, and the way to its question.</summary>
[Trait("Lane", "unit")]
public sealed class CardPageFlowTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";
    private const string Detail = "GET /sindri/board-cards/card_1";
    private const string Session = """{"ref":"codex/abc","provider":"codex","providerLabel":"Codex","id":"abc","idKnown":true,"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":null,"pid":null}""";

    private const string IssueRead = "GET /sindri/linear/issues/AW-1";
    private const string IssuePage = "https://linear.app/acme/issue/AW-1";
    private const string NotSynced = """{"title":"SND-TEST-001","detail":"No issue with that key."}""";
    private const string Synced = """{"key":"AW-1","record":"linear:issue/1","url":"https://linear.app/acme/issue/AW-1","title":"Fix the thing","team":{"id":"t","key":"AW"},"state":{"id":"s","name":"Todo","type":"unstarted"},"priority":0,"assignee":null,"project":null,"cycle":null,"labels":[],"updatedAt":"2026-01-01T00:00:00Z","link":null,"pr":null,"viewer":null,"description":"","comments":[],"removed":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;
    private readonly NeedsYouDoor _door = new();
    private readonly List<(string Title, WallTarget Target)> _terminals = [];
    private readonly BoardsViewModel _tab;

    public CardPageFlowTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _tab = new BoardsViewModel(_api, Address, new BoardDoors((title, target) => _terminals.Add((title, target)), _door), _clock);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"none"}}""");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task Nothing_of_a_card_is_read_before_it_is_opened()
    {
        _ = await Open(card: "\"issueKey\":\"AW-1\"", open: false);
        Assert.DoesNotContain(Detail, _sindri.Calls, StringComparer.Ordinal);

        _tab.Panes.Pick("card_1");
        await _tab.Reading;

        Assert.Contains(Detail, _sindri.Calls, StringComparer.Ordinal);
        Assert.Contains("GET /sindri/linear/issues/AW-1", _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_issue_whose_page_was_refused_is_asked_for_again_when_the_card_is_opened_again()
    {
        const string Issue = "GET /sindri/linear/issues/AW-1";
        _sindri.On(Issue, """{"title":"PHONE-KEY-UNREAD","detail":"locked"}""", System.Net.HttpStatusCode.Forbidden);
        _ = await Open(card: "\"issueKey\":\"AW-1\"");
        await _tab.Load();
        await _tab.Reading;
        Assert.Equal(1, _sindri.Calls.Count(static c => string.Equals(c, Issue, StringComparison.Ordinal)));

        await _tab.Panes.Back.Run();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;

        Assert.Equal(2, _sindri.Calls.Count(static c => string.Equals(c, Issue, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task An_issue_page_whose_answer_got_lost_is_asked_for_again_by_the_next_read()
    {
        const string Issue = "GET /sindri/linear/issues/AW-1";
        _ = await Open(card: "\"issueKey\":\"AW-1\"");

        await _tab.Load();
        await _tab.Reading;

        Assert.Equal(2, _sindri.Calls.Count(static c => string.Equals(c, Issue, StringComparison.Ordinal)));
    }

    // why: Sindri says "not found" also for an issue that it hasn't synced yet
    [Fact]
    public async Task An_issue_that_was_not_synced_yet_gets_its_button_when_the_card_is_opened_again()
    {
        _sindri.On(IssueRead, NotSynced, System.Net.HttpStatusCode.NotFound);
        var shown = await Open(card: "\"issueKey\":\"AW-1\"");
        _sindri.On(IssueRead, Synced);

        await _tab.Panes.Back.Run();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;

        Assert.Contains(shown.Links, static l => string.Equals(l.Address.AbsoluteUri, IssuePage, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_board_read_asks_again_for_an_issue_that_was_not_synced_and_no_more_once_it_was_found()
    {
        _sindri.On(IssueRead, NotSynced, System.Net.HttpStatusCode.NotFound);
        var shown = await Open(card: "\"issueKey\":\"AW-1\"");
        _sindri.On(IssueRead, Synced);

        await _tab.Load();
        await _tab.Reading;
        await _tab.Load();
        await _tab.Reading;

        Assert.Contains(shown.Links, static l => string.Equals(l.Address.AbsoluteUri, IssuePage, StringComparison.Ordinal));
        Assert.Equal(2, _sindri.Calls.Count(static c => string.Equals(c, IssueRead, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("\"primaryPr\":\"o/r#2\"", "https://github.com/o/r/pull/2")]
    [InlineData("\"issueKey\":\"o/r#7\"", "https://github.com/o/r/issues/7")]
    [InlineData("\"issueKey\":\"o/r/../../x#7\"", null)]
    [InlineData("\"primaryPr\":\"javascript:alert(1)#2\"", null)]
    public async Task Only_a_known_reference_becomes_a_link(string card, string? page)
    {
        var shown = await Open(card);

        Assert.Equal(page, shown.Links.SingleOrDefault()?.Address.AbsoluteUri);
    }

    [Fact]
    public async Task The_terminal_of_the_run_s_live_session_opens()
    {
        var shown = await Open(more: """ "latestRun":{"runId":"b@1:1","workflow":"b","status":"running","launchSession":"claude-code/snd-1"}""");

        await shown.OpenTerminal.Run();

        Assert.Equal(("Fix the thing", new WallTarget("claude-code", "snd-1")), Assert.Single(_terminals));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_linked_session_has_a_terminal_only_while_it_runs(bool running)
    {
        _sindri.On("GET /sindri/sessions", $$"""{"sessions":[{{(running ? Session : string.Empty)}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");

        var shown = await Open(more: "\"sessions\":[\"codex/old\",\"codex/abc\"]");

        Assert.Equal(running ? new WallTarget("codex", "abc") : null, shown.Session);
        Assert.Equal(running, shown.HasTerminal);
    }

    [Fact]
    public async Task A_question_in_Needs_You_opens_there_at_its_row()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        _door.Tab = new NeedsYouViewModel(_api, Address, new FakeAppLock(), _clock);
        await _door.Tab.Load();
        _door.Tab.Panes.IsWide = true;
        var came = 0;
        _door.Show = () => came++;

        var shown = await Open(more: "\"decisions\":[\"DEC-2\"]");
        Assert.True(shown.IsInNeedsYou);
        await shown.AnswerThere.Run();

        Assert.Equal((1, "decision:DEC-2"), (came, _door.Tab.Panes.Picked?.Id));
    }

    [Fact]
    public void Needs_You_comes_up_as_its_tab_and_any_other_page_lies_over_the_tabs()
    {
        Action<PhonePage>? show = null;
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            open =>
            {
                show = open;
                return [new PhonePage("Boards", _tab, static () => new object()), new PhonePage("Needs You", new BoardsViewModel(_api, Address), static () => new object())];
            })
        {
            Tab = "Boards",
        };
        var terminal = new PhonePage("Fix the thing", new TerminalSheet(static () => new Closing()), static () => new object());

        show!(terminal);   // why: the home screen hands it over as it makes its tabs
        Assert.Equal(("Boards", terminal), (home.Tab, home.Sheet));

        show(home.Pages[1]);
        Assert.Equal("Needs You", home.Tab);
        Assert.Null(home.Sheet);
    }

    [Theory]
    [InlineData("ask")]
    [InlineData("implement:2")]
    public async Task A_question_of_the_run_or_of_its_agent_opens_at_its_row(string node)
    {
        _sindri.On(Waits.Rows, Waits.Question("b@1:1:" + node));
        _sindri.On("GET /sindri/decisions", Waits.NoDecisions);
        _door.Tab = new NeedsYouViewModel(_api, Address, new FakeAppLock(), _clock);
        await _door.Tab.Load();
        _door.Tab.Panes.IsWide = true;

        var shown = await Open(more: """ "latestRun":{"runId":"b@1:1","workflow":"b","status":"waiting","waitingQuestion":"Push it?"}""");
        Assert.True(shown.IsInNeedsYou);
        await shown.AnswerThere.Run();

        Assert.Equal("question:b@1:1:" + node, _door.Tab.Panes.Picked?.Id);
    }

    [Fact]
    public async Task An_agent_that_stopped_without_a_question_still_reads_as_waiting()
    {
        var shown = await Open(more: """ "latestRun":{"runId":"b@1:1","workflow":"b","status":"waiting"}""");

        Assert.Contains(shown.Chips, static c => string.Equals(c.Text, "needs you", StringComparison.Ordinal));
        Assert.Null(shown.Question);
    }

    [Fact]
    public async Task The_reply_card_goes_while_a_question_waits_and_comes_back()
    {
        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"question","target":"q1","question":"Go on?"}}""");
        var shown = await Open();
        Assert.False(shown.HasTalk);
        var told = new List<string?>();
        shown.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"busy"}}""");
        await _tab.Load();
        await _tab.Reading;

        Assert.True(shown.HasTalk);
        Assert.Contains(nameof(shown.HasTalk), told, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_question_that_Needs_You_does_not_have_yet_shows_without_a_way_there()
    {
        var shown = await Open(more: """ "latestRun":{"runId":"b@1:1","workflow":"b","status":"waiting","waitingQuestion":"Push it?"}""");

        Assert.Equal(("Push it?", false), (shown.Question, shown.IsInNeedsYou));
    }

    [Fact]
    public async Task The_shown_card_is_read_again_only_while_somebody_looks()
    {
        _ = await Open(more: "\"sessions\":[\"codex/abc\"]");
        IPhoneTab tab = _tab;
        var before = _sindri.Calls.Count;
        _clock.Advance(BoardsViewModel.Every);
        Assert.Equal(before, _sindri.Calls.Count);

        tab.Shown(on: true);
        _clock.Advance(BoardsViewModel.Every);
        await _tab.Reading;
        Assert.Equal([Detail, "GET /sindri/sessions"], _sindri.Calls.Skip(before), StringComparer.Ordinal);

        tab.Shown(on: false);
        _clock.Advance(BoardsViewModel.Every * 3);
        await _tab.Reading;
        Assert.Equal(before + 2, _sindri.Calls.Count);
    }

    [Fact]
    public async Task A_card_this_phone_moved_says_where_it_went_and_the_text_typed_on_it_stays()
    {
        var shown = await Open();
        shown.Talk!.Draft = "Half a thou";
        _sindri.On("POST /sindri/board-cards/move", """{"card":{"id":"card_1","column":"To Do","title":"Fix the thing","version":2}}""");
        Board("To Do");

        await shown.Moves[0].Open.Run();

        Assert.Equal((true, true, CardLabels.Moved("To Do")), (_tab.Panes.IsPage, _tab.Panes.IsGone, _tab.Gone));
        await _tab.Panes.Back.Run();
        Assert.Equal((false, false), (_tab.Panes.IsPage, _tab.Panes.IsGone));
        await _tab.Columns[0].Open.Run();
        Assert.Equal("Half a thou", Assert.Single(_tab.Cards).Talk!.Draft);
    }

    [Fact]
    public void The_terminal_page_streams_only_while_it_is_seen()
    {
        var opened = new List<Closing>();
        using var sheet = new TerminalSheet(() =>
        {
            opened.Add(new Closing());
            return opened[^1];
        });

        sheet.Shown(on: true);
        sheet.Shown(on: true);
        Assert.False(Assert.Single(opened).IsClosed);

        sheet.Shown(on: false);
        Assert.True(opened[0].IsClosed);
        sheet.Shown(on: true);
        Assert.Equal(2, opened.Count);
    }

    private static Uri Address() => RemoteSindri.Address(5000);

    private void Board(string column, string? card = null, string? more = null) => _sindri.On("GET /sindri/boards/brd_1", $$$"""
        {"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"{{{column}}}","title":"Fix the thing","version":1{{{(card is null ? string.Empty : "," + card)}}}}{{{(more is null ? string.Empty : "," + more)}}}}],"prOnly":[],"leftBehind":0}}
        """.ReplaceLineEndings(string.Empty));

    private async Task<PhoneBoardCard> Open(string? card = null, string? more = null, bool open = true)
    {
        Board("In Progress", card, more);
        await _tab.Load();
        if (open)
        {
            _tab.Panes.Pick("card_1");
            await _tab.Reading;
        }

        return Assert.Single(_tab.Cards);
    }

    private sealed class Closing : IWallTerminal
    {
        internal bool IsClosed { get; private set; }

        // why: a unit test has no UI thread to make a control on
        public Avalonia.Controls.Control View => null!;

        public void Dispose() => IsClosed = true;
    }
}
