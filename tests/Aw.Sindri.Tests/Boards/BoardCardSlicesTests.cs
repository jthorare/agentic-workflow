using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The card slices (issue 5247; agent parity Ph3d): an authenticated caller (owner or agent session) may run every card write and read while no caller gets SND-AUTH-002; work with no ticket gets one
/// card per local key, and one per command without a key; a Linear issue is named by its id, never by its key.
/// </summary>
public sealed class BoardCardSlicesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static UpsertBoardCardService Upsert(BoardCardsHarness h) => new(h.Cards(), h.Boards.Slice.Callers);

    private sealed class NothingSaid : IAgentLastMessage
    {
        public ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }

    private static GetBoardCardService Read(BoardCardsHarness h, ICardWakes? wakes = null, ICardSeats? seats = null)
    {
        var none = new NoCardReplies();
        var views = h.Boards.Views.Views;
        var targets = new CardReplyTargets(views, new InMemoryWorkflowRunStore(h.Boards.Slice.Clock), h.Boards.Slice.Store, h.Boards.Slice.Events, none, new FakeLaunchFiles());
        var composer = new OpenPrBoardComposer(views, new FakeReviewFacts(), new NoSummaries(), h.Boards.Slice.Profiles, h.Boards.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot()));
        var boards = new BoardReading(views, composer, new CardStatuses(new InMemorySessionSnapshot(), h.Boards.Slice.Clock));
        return new(h.Cards(), h.Boards.Views.Progress, h.Boards.Slice.Callers, new CardReplyReader(new BoardReplyHistory(views), none, targets, views, new NothingSaid(), wakes ?? new NoWakes()), boards, new CardExtras(seats ?? new NoCardSeat(), new CardReplyServiceTests.SaidBrief(), NullLogger<CardExtras>.Instance));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_cards_read_names_what_waits_in_its_queue()
    {
        using var home = new TempHome();
        using var database = new LedgerDatabase(new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml")), new FakeTimeProvider(KnownInstants.Epoch));
        var queue = new SqliteCardWakes(database);
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "waits"), Token)).Value.Card.Id;
        Assert.True((await queue.Add(new NewCardWake(card, "11111111-1111-4111-8111-111111111111", "h", "go on", "owner"), Token)).IsSuccess);
        await h.Boards.CatchUp();

        var read = await Read(h, queue).Handle(new GetBoardCardRequest(card.Value), Token);

        var waiting = Assert.Single(read.Value.Reply!.Waiting!);   // why: a person's read holds the reply state, and one message waits
        Assert.Equal("11111111-1111-4111-8111-111111111111", waiting.ReplyId.Value);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("The folder /src/app is missing, so put it back and the agent comes back by itself. Your message waits.", "The folder /src/app is missing, so put it back and the agent comes back by itself. Your message waits.")]
    [InlineData(null, "Waiting, no agent runs. You can take the message back.")]
    public async Task A_waiting_message_says_what_holds_its_agent_back(string? held, string note)
    {
        using var home = new TempHome();
        using var database = new LedgerDatabase(new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml")), new FakeTimeProvider(KnownInstants.Epoch));
        var queue = new SqliteCardWakes(database);
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "held"), Token)).Value.Card.Id;
        const string message = "11111111-1111-4111-8111-111111111111";
        Assert.True((await queue.Add(new NewCardWake(card, message, "h", "go on", "owner"), Token)).IsSuccess);
        await h.Boards.CatchUp();

        var read = await Read(h, queue, new EndedSeat(message, held)).Handle(new GetBoardCardRequest(card.Value), Token);

        Assert.Equal(note, Assert.Single(read.Value.Reply!.Waiting!).Note);   // why: a person's read holds the reply state, and one message waits
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Work_with_no_ticket_gets_one_card_per_local_key()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var first = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Tidy the logs", LocalKey: "tidy-logs"), Token);
        var retry = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Tidy the logs", LocalKey: " tidy-logs "), Token);
        var other = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Tidy the logs", LocalKey: "other"), Token);

        Assert.True(first.IsSuccess, first.IsError ? first.Error.ToString() : null);
        Assert.Equal((true, false, first.Value.Card.Id), (first.Value.Changed, retry.Value.Changed, retry.Value.Card.Id));
        Assert.NotEqual(first.Value.Card.Id, other.Value.Card.Id);
        Assert.Equal((BoardCardSource.Local, BoardCardIds.Local("tidy-logs").Identity), (first.Value.Card.Source?.Kind, first.Value.Card.Source?.Identity));
        Assert.Null(first.Value.Card.IssueKey);
        Assert.Equal(2, (await h.AllCards()).Count);
        Assert.True(first.Value.Accepted.Sequence > 0);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_key_the_local_id_comes_from_the_command_so_a_run_that_retries_under_one_command_gets_one_card()
    {
        var h = await BoardCardsHarness.Start();
        var caller = A.Caller().Human().Build();
        using var entered = h.Boards.Slice.Callers.Enter(caller);

        var first = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "No ticket"), Token);
        var again = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "No ticket"), Token);

        var expected = BoardCardIds.For(BoardCardsHarness.Work, BoardCardIds.Local(caller.CommandId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal((expected, expected, false), (first.Value.Card.Id, again.Value.Card.Id, again.Value.Changed));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_linear_issue_is_named_by_its_id_and_never_by_its_key()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var byKey = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LinearIssue: "AW-12"), Token);
        var both = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LinearIssue: BoardCardsHarness.Issue, LocalKey: "k"), Token);
        var badBoard = await Upsert(h).Handle(new UpsertBoardCardRequest("not a board", "Title"), Token);
        var byId = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", "linear:issue/" + BoardCardsHarness.Issue, "AW-12", "acme"), Token);

        Assert.All([byKey, both, badBoard], static r => Assert.Equal(SindriErrors.InvalidInput.Code, r.Error.Code));
        Assert.Contains("not by its key", byKey.Error.Message, StringComparison.Ordinal);
        Assert.Equal((BoardCardsHarness.Issue, "acme", "AW-12"), (byId.Value.Card.Source?.Identity, byId.Value.Card.Source?.Workspace, byId.Value.Card.IssueKey));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_session_may_run_every_card_write_with_its_own_actor_and_no_caller_is_refused()
    {
        var h = await BoardCardsHarness.Start();
        var before = h.Boards.Slice.Store.Events.Count;
        var nobodyWrite = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k-nobody"), Token);
        var nobodyRead = await Read(h).Handle(new GetBoardCardRequest("crd_nobody"), Token);
        var nobodyEvents = h.Boards.Slice.Store.Events.Count;

        using var session = h.Boards.Session();
        var add = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k-session"), Token);
        Assert.True(add.IsSuccess, add.IsError ? add.Error.ToString() : null);
        var card = add.Value.Card.Id.Value;
        var link = await new LinkBoardCardService(h.Cards(), h.Gate(), h.Boards.Views.Views, h.Boards.Slice.Callers, NullLogger<LinkBoardCardService>.Instance).Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Run, "r1"), Token);
        var reopen = await new ReopenBoardCardService(h.Cards(), h.Gate(), h.Boards.Slice.Callers).Handle(new ReopenBoardCardRequest(card, "again"), Token);
        await h.Boards.CatchUp();
        var read = await Read(h).Handle(new GetBoardCardRequest(card), Token);
        var missing = await Read(h).Handle(new GetBoardCardRequest("crd_none"), Token);

        Assert.Equal((SindriErrors.AuthRefused.Code, "SND-AUTH-002"), (nobodyWrite.Error.Code, SindriErrors.AuthRefused.Code));
        Assert.Equal(SindriErrors.AuthRefused.Code, nobodyRead.Error.Code);
        Assert.Equal(before, nobodyEvents);
        Assert.True(link.IsSuccess, link.IsError ? link.Error.ToString() : null);
        Assert.True(reopen.IsSuccess, reopen.IsError ? reopen.Error.ToString() : null);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        Assert.Equal((add.Value.Card.Id, 3), (read.Value.Card.Id, read.Value.History.Count));
        Assert.All(h.Boards.Slice.Store.Events.Where(static e => e.Envelope.Type.StartsWith("board.card.", StringComparison.Ordinal)),
            static e => Assert.StartsWith("session:", e.Envelope.Actor, StringComparison.Ordinal));
        Assert.Equal(SindriErrors.CardNotFound.Code, missing.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("proof-passed:")]
    [InlineData("reviewed-sha:")]
    public async Task Only_a_workflow_links_a_proof_or_review_mark(string prefix)
    {
        var h = await BoardCardsHarness.Start();
        BoardCardId card;
        using (h.Boards.Human())
        {
            card = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "marked"), Token)).Value.Card.Id;
        }

        await h.Boards.CatchUp();
        var gate = h.Gate();
        var callers = h.Boards.Slice.Callers;
        var request = new LinkBoardCardRequest(card.Value, BoardCardLinkKind.Evidence, prefix + "0123456789abcdef0123456789abcdef01234567@run");
        var service = new LinkBoardCardService(h.Cards(gate), gate, h.Boards.Views.Views, callers, NullLogger<LinkBoardCardService>.Instance);

        using (h.Boards.Session())
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await service.Handle(request, Token)).Error.Code);
        }

        using (callers.EnterService("host"))
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await service.Handle(request, Token)).Error.Code);
        }

        var authority = new OwnerWorkflowAuthority(new InMemoryWorkflowRunStore(h.Boards.Slice.Clock), new InMemoryWorkflowStore(h.Boards.Slice.Clock), h.Boards.Slice.Store, h.Boards.Slice.Events);
        var withoutRun = await new WorkflowBoardCardLinker(h.Cards(gate), callers, gate, authority)
            .Link(new BoardCardToLink(card, BoardCardLinkKind.Evidence, request.Reference, Primary: false, From: null), Token);
        Assert.Equal(SindriErrors.AuthRefused.Code, withoutRun.Error.Code);

        using (callers.EnterService("workflow"))
        {
            var byWorkflow = await service.Handle(request, Token);
            Assert.True(byWorkflow.IsSuccess, byWorkflow.IsError ? byWorkflow.Error.ToString() : null);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_link_to_nothing_sindri_launched_is_kept_with_a_warning()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "warned"), Token)).Value.Card.Id.Value;
        var link = new LinkBoardCardService(h.Cards(), h.Gate(), h.Boards.Views.Views, h.Boards.Slice.Callers, NullLogger<LinkBoardCardService>.Instance);

        var unknown = await link.Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Session, "sindri-0123456789ab"), Token);
        var run = await link.Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Run, "r1"), Token);

        Assert.True(unknown.Value.Changed);
        Assert.Contains("No session that Sindri launched has this id", unknown.Value.Warning, StringComparison.Ordinal);
        Assert.Null(run.Value.Warning);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_can_upsert_link_and_reopen_a_card_and_every_event_carries_the_human_actor()
    {
        var h = await BoardCardsHarness.Start();
        var before = h.Boards.Slice.Store.Events.Count;
        using var human = h.Boards.Human();

        var added = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Login times out", LocalKey: "owner-card"), Token);
        var card = added.Value.Card.Id.Value;
        var linked = await new LinkBoardCardService(h.Cards(), h.Gate(), h.Boards.Views.Views, h.Boards.Slice.Callers, NullLogger<LinkBoardCardService>.Instance)
            .Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Pr, "jthorare/agentic-workflow#101", Primary: true, From: "run:r1"), Token);
        var reopened = await new ReopenBoardCardService(h.Cards(), h.Gate(), h.Boards.Slice.Callers)
            .Handle(new ReopenBoardCardRequest(card, "QA regression"), Token);

        var written = h.Boards.Slice.Store.Events.Skip(before).ToList();
        Assert.All([added, linked, reopened], static r => Assert.True(r.IsSuccess && r.Value.Changed, r.IsError ? r.Error.ToString() : "not changed"));
        Assert.Equal(
            [EventTypes.BoardCardAdded, EventTypes.BoardCardPrBound, EventTypes.BoardCardLinked, EventTypes.BoardCardReopened],
            written.Select(static e => e.Envelope.Type), StringComparer.Ordinal);
        Assert.All(written, static e => Assert.StartsWith("human:", e.Envelope.Actor, StringComparison.Ordinal));
    }

    // issue 5809: a '#number' at the start of a typed title, or a linked issue URL, gives the card its issue key
    [Theory, Trait("Lane", "unit")]
    [InlineData("#5230 some title", "GH-5230")]
    [InlineData("https://github.com/acme/api/issues/41 login times out", "GH-41")]
    [InlineData("https://github.com/acme/api/issues/41#issuecomment-345 login times out", "GH-41")]
    [InlineData("Fix the #2 crash", null)]
    public async Task A_typed_title_that_names_an_issue_gives_the_card_its_key(string title, string? key)
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var added = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, title, LocalKey: "typed"), Token);

        Assert.Equal(key, added.Value.Card.IssueKey);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Linking_an_issue_url_gives_a_card_without_a_key_that_issues_key()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Login times out", LocalKey: "linked"), Token)).Value.Card.Id.Value;
        var link = new LinkBoardCardService(h.Cards(), h.Gate(), h.Boards.Views.Views, h.Boards.Slice.Callers, NullLogger<LinkBoardCardService>.Instance);

        var first = await link.Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Evidence, "https://github.com/acme/api/issues/41"), Token);
        var second = await link.Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Evidence, "https://github.com/acme/api/issues/42"), Token);

        Assert.Equal("GH-41", first.Value.Card.IssueKey);
        Assert.Equal("GH-41", second.Value.Card.IssueKey);   // the first key stays
    }

    [Fact, Trait("Lane", "unit")]
    public void The_card_writes_are_desk_rows_a_session_may_run()
    {
        var rows = BoardRows.All.Where(static r => r.Route?.StartsWith("/sindri/board-cards", StringComparison.Ordinal) == true && string.Equals(r.Ui, "ready", StringComparison.Ordinal) && !r.OwnerOnly).ToList();

        Assert.Equal(["UpsertBoardCard", "LinkBoardCard", "ReopenBoardCard", "ArchiveBoardCard:remove", "ArchiveBoardCard:restore", "SetBoardCardDetails", "SetBoardCardHandsOff", "FreezeProofCheck", "ProveFix", "MoveBoardCard", "FinishColumnSkill"], rows.Select(static r => r.Action.Value), StringComparer.Ordinal);
        // 'prove' runs for minutes, so it is a job
        Assert.All(rows, static r => Assert.Equal(string.Equals(r.Action.Value, "ProveFix", StringComparison.Ordinal) ? (ActionClass.Job, true, false) : (ActionClass.Desk, true, true), (r.Class, r.SessionOk, r.ReadsViews)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Merging_a_card_is_the_owners_alone()
    {
        var merge = BoardRows.All.Single(static r => string.Equals(r.Action.Value, "MergeCard", StringComparison.Ordinal));

        Assert.Equal((true, false, true), (merge.OwnerOnly, merge.SessionOk, merge.Destructive));
    }

    /// <summary>The seat of an ended agent with one waiting message, and what holds it.</summary>
    private sealed class EndedSeat(string message, string? held) : ICardSeats
    {
        public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<CardAgentSeat>>(new CardAgentSeat(Generation: 0, "none", "ended", "wake", Resumable: true, Queued: 1, [new CardWaitingMessage(message, "go on", "owner", KnownInstants.Epoch) { Note = held }], Refusal: null));
    }
}
