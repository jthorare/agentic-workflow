using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WaitingNotice;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Notifications;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.WaitingNotice;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.WaitingNotice;

/// <summary>A row that blocks work and has waited 20 seconds is told once, as a banner that names the board and never the question (issue 3026).</summary>
[Lane(TestLane.Unit)]
public sealed class TellWaitingServiceTests
{
    private const string Secret = "Shall I drop the orders table?";
    private readonly ViewsHarness _views = new();
    private readonly InMemoryDeskNotices _banners = new();
    private readonly InMemoryWaitingMarks _marks = new();
    private readonly InMemorySessionSnapshot _sessions = new();
    private readonly List<(string Session, DateTimeOffset Since, LaunchId? Launch)> _asking = [];
    private IAskingCards? _unreadable;
    private readonly Dictionary<string, string> _titles = new(StringComparer.Ordinal);
    private readonly Heard _heard = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Which theme?", false)]
    [InlineData("Deploy to production?", true)]
    public async Task The_notification_uses_the_hosts_triage_risk(string question, bool highRisk)
    {
        await _views.Fold(EventTypes.WorkflowQuestion,
            new WorkflowQuestionPayload(Run(1), NodeId.From("ask"), question, [], Default: null, TimeoutAt: null, "service:workflow"));
        Advance(20);

        _ = await Look();

        Assert.Equal(highRisk, _heard.HighRisk);
        Assert.Null(_heard.Target);
    }

    [Fact]
    public async Task Row_that_waits_20_seconds_is_told_once()
    {
        await Ask(1);

        Advance(19);
        var early = await Look();
        Advance(1);
        var due = await Look();
        Advance(60);
        var later = await Look();

        Assert.Equal((0, 1, 0), (early, due, later));
        Assert.Equal("Something waits for you.", Assert.Single(_banners.Sent).Text);
    }

    [Fact]
    public async Task Answered_within_20_seconds_is_silent()
    {
        await Ask(1);
        Advance(10);
        _ = await Look();
        await _views.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(Run(1), NodeId.From("ask"), "no", "human"));
        Advance(30);

        Assert.Equal(0, await Look());
        Assert.Empty(_banners.Sent);
    }

    [Fact]
    public async Task Five_rows_at_once_make_one_banner()
    {
        for (var n = 1; n <= 5; n++)
        {
            await Ask(n);
        }

        Advance(20);

        Assert.Equal(5, await Look());
        var banner = Assert.Single(_banners.Sent);
        Assert.Equal(("5 things wait for you.", "home/needs-you"), (banner.Text, banner.DeepLink));
    }

    [Fact]
    public async Task Restart_tells_nothing_twice()
    {
        using var home = new TempHome();
        var settings = new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml"));
        await Ask(1);
        Advance(20);
        using (var marks = new FileWaitingMarks(settings))
        {
            Assert.Equal(1, await Look(marks));
        }

        await Ask(2);
        Advance(20);
        using var after = new FileWaitingMarks(settings);

        Assert.Equal(1, await Look(after));   // the second row only
        Assert.Equal(2, _banners.Sent.Count);
    }

    [Fact]
    public async Task Banner_holds_the_board_and_no_question()
    {
        await Ask(1);
        await OnBoard(Run(1), "Atlas");
        Advance(20);

        _ = await Look();

        var banner = Assert.Single(_banners.Sent);
        Assert.Equal("A card waits for you.", banner.Text);
        Assert.Equal("card/brd-1/crd-1", banner.DeepLink);
        Assert.Equal("crd-1", _heard.Target);
        Assert.DoesNotContain("orders", banner.Text + banner.ItemTitle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Banner_for_rows_partly_on_a_board_says_that_only_some_are_on_it()
    {
        await Ask(1);
        await Ask(2);
        await OnBoard(Run(1), "Atlas");
        Advance(20);

        _ = await Look();

        Assert.Equal("2 things wait for you, some on the board Atlas.", Assert.Single(_banners.Sent).Text);
    }

    [Fact]
    public async Task The_banner_setting_off_shows_none()
    {
        await Ask(1);
        Advance(20);

        _ = await Look(banners: false);

        Assert.Empty(_banners.Sent);
    }

    [Fact]
    public async Task An_agent_that_asks_on_a_card_is_told_once_after_20_seconds()
    {
        await Card("crd-1", "Print the delivery list");
        await Asks("ses_1", "crd-1");

        Advance(19);
        var early = await Look();
        Advance(1);
        var due = await Look();
        Advance(60);
        var later = await Look();

        Assert.Equal((0, 1, 0), (early, due, later));
        var banner = Assert.Single(_banners.Sent);
        Assert.Equal(("Print the delivery list waits for you.", "card/brd-1/crd-1"), (banner.Text, banner.DeepLink));
    }

    [Fact]
    public async Task An_agent_answered_within_20_seconds_is_silent_and_a_later_ask_is_told()
    {
        await Card("crd-1", "Print the delivery list");
        await Asks("ses_1", "crd-1");
        Advance(10);
        _ = await Look();
        _asking.Clear();
        Advance(30);
        var answered = await Look();

        _asking.Add(("ses_1", _views.Slice.Clock.GetUtcNow(), null));
        Advance(20);
        var again = await Look();

        Assert.Equal((0, 1), (answered, again));
    }

    [Fact]
    public async Task An_asking_agent_linked_to_a_card_belongs_to_it_and_not_to_the_card_its_title_names()
    {
        await Card("crd-1", "Print the delivery list");
        await Card("crd-2", "Count the boxes", "ENG-2");
        await Asks("ses_1", "crd-1");
        _titles["ses_1"] = "ENG-2 follow-up";
        Advance(20);

        _ = await Look();

        Assert.Equal("card/brd-1/crd-1", Assert.Single(_banners.Sent).DeepLink);
    }

    [Theory]
    [InlineData(0)]    // both are due at the same look
    [InlineData(25)]   // the agent asks after the question was told
    public async Task A_card_with_a_question_and_an_asking_agent_gets_one_banner(int later)
    {
        await Ask(1);
        await OnBoard(Run(1), "Atlas");
        Advance(later);
        _ = await Look();
        await Asks("ses_1", "crd-1");
        Advance(20);
        _ = await Look();
        Advance(60);
        _ = await Look();

        Assert.Equal("card/brd-1/crd-1", Assert.Single(_banners.Sent).DeepLink);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_asking_agent_on_a_card_that_is_gone_is_silent(bool archivedBoard)
    {
        await Card("crd-1", "Print the delivery list");
        await Asks("ses_1", "crd-1");
        await (archivedBoard
            ? _views.Fold(EventTypes.BoardArchived, new BoardArchived(BoardId.From("brd-1")))
            : _views.Fold(EventTypes.BoardCardRemoved, new BoardCardRemoved(BoardCardId.From("crd-1"))));
        Advance(20);

        Assert.Equal(0, await Look());
    }

    [Fact]
    public async Task Two_cards_whose_agents_ask_make_one_banner_that_counts_them()
    {
        await Card("crd-1", "Print the delivery list");
        await Card("crd-2", "Fix the date picker");
        await Asks("ses_1", "crd-1");
        await Asks("ses_2", "crd-2");
        Advance(20);

        _ = await Look();

        var banner = Assert.Single(_banners.Sent);
        Assert.Equal(("2 things wait for you on the board Atlas.", "home/needs-you"), (banner.Text, banner.DeepLink));
    }

    // a Start links its launch on the card and nothing puts it in the session links view
    [Fact]
    public async Task An_agent_that_a_Start_began_on_a_card_is_told()
    {
        var launch = LaunchId.From("LCH-" + new string('1', 32));
        var item = ItemId.From("ITM-" + new string('3', 32));
        var agent = AgentId.From("claude-code");
        await Card("crd-1", "Print the delivery list");
        await _views.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(BoardCardId.From("crd-1"), BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(launch), From: null));
        await _views.Fold(EventTypes.ItemOpenRequested, new ItemOpenRequested(launch, item, LaunchMode.Open, agent, "click"));
        await _views.Fold(EventTypes.LaunchStarted, new LaunchStarted(launch, item, LaunchMode.Open, agent, SessionId.From("conversation"), "tab",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:" + new string('a', 64)));
        _asking.Add(("conversation", _views.Slice.Clock.GetUtcNow(), launch));
        Advance(20);

        _ = await Look();

        Assert.Equal("card/brd-1/crd-1", Assert.Single(_banners.Sent).DeepLink);
    }

    [Theory]
    [InlineData(10)]   // the second asks before the card was told
    [InlineData(25)]   // and after it
    public async Task A_card_with_two_asking_agents_is_told_once_also_when_the_older_is_answered(int second)
    {
        await Card("crd-1", "Print the delivery list");
        await Asks("ses_1", "crd-1");
        Advance(second);
        _ = await Look();
        await Asks("ses_2", "crd-1");
        Advance(30 - second);
        _ = await Look();
        _asking.RemoveAt(0);
        Advance(60);
        _ = await Look();

        _ = Assert.Single(_banners.Sent);
    }

    [Fact]
    public async Task A_batch_counts_what_is_new_and_all_that_waits()
    {
        await Ask(1);
        await Ask(2);
        Advance(20);
        _ = await Look();
        await Ask(3);
        Advance(20);

        _ = await Look();

        Assert.Equal([(2, 2), (1, 3)], _heard.Batches);
        Assert.Equal([2, 3], _heard.Waiting);
    }

    [Fact]
    public async Task A_failed_read_of_the_asking_agents_still_tells_the_questions()
    {
        _unreadable = new FailingAskingCards();
        await Ask(1);
        Advance(20);

        var failed = await Assert.ThrowsAnyAsync<Xunit.Sdk.XunitException>(() => Look());

        Assert.Contains("SND-TEST", failed.Message, StringComparison.Ordinal);   // the read's error is still reported
        _ = Assert.Single(_banners.Sent);
        Assert.True(_heard.Partial);
        Assert.Empty(_heard.Waiting);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_question_on_a_card_that_is_gone_is_told_without_it(bool archivedBoard)
    {
        await Ask(1);
        await OnBoard(Run(1), "Atlas");
        await (archivedBoard
            ? _views.Fold(EventTypes.BoardArchived, new BoardArchived(BoardId.From("brd-1")))
            : _views.Fold(EventTypes.BoardCardRemoved, new BoardCardRemoved(BoardCardId.From("crd-1"))));
        Advance(20);

        _ = await Look();

        var banner = Assert.Single(_banners.Sent);
        Assert.Equal("Something waits for you.", banner.Text);
        Assert.DoesNotContain("card/", banner.DeepLink, StringComparison.Ordinal);
    }

    private sealed class Heard : IWaitingTeller
    {
        public List<(int New, int Total)> Batches { get; } = [];

        public bool Partial { get; private set; }

        public bool? HighRisk { get; private set; }

        public string? Target { get; private set; }

        public List<int> Waiting { get; } = [];

        public ValueTask Still(int waiting, CancellationToken cancellationToken)
        {
            Waiting.Add(waiting);
            return ValueTask.CompletedTask;
        }

        public ValueTask Tell(WaitingBatch batch, CancellationToken cancellationToken)
        {
            Batches.Add((batch.Count, batch.Total));
            Partial = batch.Partial;
            HighRisk = batch.HighRisk;
            Target = batch.Target;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FailingAskingCards : IAskingCards
    {
        public ValueTask<Result<IReadOnlyList<AskingCard>>> Due(DateTimeOffset now, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<IReadOnlyList<AskingCard>>>(new Error("SND-TEST", ErrorKind.Unavailable, "no read"));

        public ValueTask<Result<IReadOnlyList<AskingCard>>> All(DateTimeOffset now, CancellationToken cancellationToken) => Due(now, cancellationToken);
    }

    private async Task Card(string card, string title, string? issueKey = null)
    {
        var board = BoardId.From("brd-1");
        if (card == "crd-1")
        {
            await _views.Fold(EventTypes.BoardCreated, new BoardCreated(board, "Atlas", ["To Do", "Done"], Repo: null));
        }

        await _views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(card), board, "To Do", title, issueKey, PrimaryPr: null));
    }

    private async Task Asks(string session, string card)
    {
        await _views.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From(session), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From(card)));
        _asking.Add((session, _views.Slice.Clock.GetUtcNow(), null));
    }

    private static WorkflowRunId Run(int n) => WorkflowRunId.From(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"nightly@3:{n}"));

    private Task Ask(int n) => _views.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(Run(n), NodeId.From("ask"), Secret, [], Default: null, TimeoutAt: null, "service:workflow"));

    private void Advance(int seconds) => _views.Slice.Clock.Advance(TimeSpan.FromSeconds(seconds));

    private async Task<int> Look(IWaitingMarks? marks = null, bool banners = true)
    {
        var slice = _views.Slice;
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var live = SliceHarness.Profile();
        var profile = live.Profile with { Notifications = new NotificationSettings(banners) };
        _ = await slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), live.Source), Token);
        var now = slice.Clock.GetUtcNow();
        _sessions.Publish(new SessionSnapshot(
            [.. _asking.Select(a => new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(a.Session)), 1, 1, SessionState.Asking, StateSource.Hook, a.Since) { LaunchId = a.Launch, Title = _titles.GetValueOrDefault(a.Session) })], [], [], now));
        var banner = new WaitingBanner(_banners, slice.Profiles, new PassThroughScrubber());
        var service = new TellWaitingService(_views.Views, _views.Progress, new WaitingBoards(_views.Views, runs), _unreadable ?? new BoardAskingCards(_views.Views, _sessions), marks ?? _marks, [banner, _heard], slice.Clock);
        var told = await service.Handle(new TellWaitingRequest(), Token);
        Assert.True(told.IsSuccess, told.IsError ? told.Error.ToString() : null);
        return told.Value.Told;
    }

    // a card on a board that is linked to the run, as the board views hold them
    private async Task OnBoard(WorkflowRunId run, string name)
    {
        var board = BoardId.From("brd-1");
        var card = BoardCardId.From("crd-1");
        var at = _views.Slice.Clock.GetUtcNow();
        var target = BoardCardTarget.Of(BoardCardLinkKind.Run, run.Value);
        var seed = Recorded.Of(_views.Slice.Events, SeedType, new ServiceRan(_views.Slice.Ids.New<CommandId>(), ServiceName.From("heartbeat"), at, ServiceOutcome.Ok, Code: null), 100_000);
        _ = (await _views.Views.Apply([seed], [new SeedRows(async rows =>
        {
            _ = (await rows.Put(ViewNames.Boards, board.Value, new BoardRow(board, name, ["Todo"], Repo: null, at), Token)).Value;
            _ = (await rows.Put(ViewNames.BoardCards, card.Value, new BoardCardRow(card, board, "Todo", "A card", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, at), Token)).Value;
            return await rows.Put(ViewNames.BoardCardHistory, BoardCardHistoryRow.Key(card, 1), new BoardCardHistoryRow(card, board, 1, at, "human", BoardCardChange.Linked, target), Token);
        })], at, Token)).Value;
    }

    private const string SeedType = "test.seed";

    private sealed class SeedRows(Func<IViewRows, ValueTask<Result<Unit>>> write) : IProjection
    {
        public IReadOnlyList<string> Views => [ViewNames.Boards, ViewNames.BoardCards, ViewNames.BoardCardHistory];

        public bool Handles(string eventType) => eventType == SeedType;

        public async ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken) => await write(rows);
    }
}
