using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Connections.GitHub;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

[Lane(TestLane.Unit)]
public sealed class BoardClosedIssueSweepTests
{
    private static readonly DateTimeOffset _now = KnownInstants.Epoch;
    private static readonly DateTimeOffset _enteredDone = _now.AddDays(-2);
    private static readonly BoardId _board = BoardId.From("brd_roadmap");

    private static readonly BoardId _otherBoard = BoardId.From("brd_other");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Moves_closed_github_and_linear_cards_to_done_while_leaving_open_handsoff_and_active_run_cards_alone()
    {
        var rig = new Rig(
            Card("crd_gh_closed", "Backlog", "GH-5512"),
            Card("crd_gh_open", "To Do", "GH-5430"),
            Card("crd_lin_closed", "In Progress", "FRN-8949"),
            Card("crd_handsoff", "Backlog", "GH-5513") with { HandsOff = true },
            Card("crd_running", "To Do", "GH-5514"),
            Card("crd_archived", "Done", "GH-5515") with { Archived = true })
        {
            Closed = ["GH-5512", "FRN-8949", "GH-5513", "GH-5514", "GH-5515"],
            Runs = [ActiveRun("crd_running")],
        };

        Assert.Equal(2, await rig.Run());

        // why: not archived yet, so the owner sees them in Done for a day
        Assert.Equal([("crd_gh_closed", "Done", false), ("crd_lin_closed", "Done", false)], rig.Moved);
        Assert.All(rig.Writer.Moves, static m => Assert.True(m.Automated));
        Assert.Equal(["FRN-8949", "GH-5430", "GH-5512"], rig.Index.Asked.Select(static r => r.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_closed_issue_of_one_repo_does_not_move_the_card_with_the_same_number_in_another()
    {
        var rig = new Rig(Card("crd_here", "To Do", "#5"), Card("crd_there", "To Do", "#5") with { Board = _otherBoard }) { Closed = ["jthorare/agentic-workflow #5"] };

        _ = await rig.Run();

        Assert.Equal([("crd_here", "Done", false)], rig.Moved);
    }

    [Theory]
    [InlineData(null)]          // a card a person made has no issue to close
    [InlineData("FRN-8949")]    // its issue is still open
    public async Task A_card_that_stood_in_done_for_a_day_is_archived_where_it_stands(string? issueKey)
    {
        var rig = new Rig(Card("crd_done", "done", issueKey));

        Assert.Equal(1, await rig.Run());

        Assert.Equal([("crd_done", "Done", true)], rig.Moved);
        Assert.Empty(rig.Index.Asked);   // Done says enough: the tracker isn't asked
    }

    [Fact]
    public async Task A_card_in_done_for_less_than_a_day_stays()
    {
        var rig = new Rig(
            Card("crd_fresh", "Done", issueKey: null) with { UpdatedAt = _now - BoardRestingCards.Visible + TimeSpan.FromMinutes(1) },
            Card("crd_rested", "Done", issueKey: null) with { UpdatedAt = _now - BoardRestingCards.Visible });

        Assert.Equal(1, await rig.Run());

        Assert.Equal([("crd_rested", "Done", true)], rig.Moved);
    }

    [Fact]
    public async Task A_done_card_the_owner_took_over_or_a_run_works_on_stays()
    {
        var rig = new Rig(Card("crd_handsoff", "Done", issueKey: null) with { HandsOff = true }, Card("crd_running", "Done", issueKey: null)) { Runs = [ActiveRun("crd_running")] };

        Assert.Equal(0, await rig.Run());

        Assert.Empty(rig.Writer.Moves);
    }

    [Fact]
    public async Task A_done_card_stays_until_somebody_saw_the_run_that_failed_after_it_was_done()
    {
        var failed = FailedRun("crd_gate", _enteredDone.AddMinutes(1), _enteredDone.AddMinutes(5));
        var unseen = new Rig(Card("crd_gate", "Done", issueKey: null)) { Runs = [failed] };
        _ = await unseen.Store.Insert(Stored(failed, seenAt: null), Token);
        var seen = new Rig(Card("crd_gate", "Done", issueKey: null)) { Runs = [failed] };
        _ = await seen.Store.Insert(Stored(failed, _now), Token);

        Assert.Equal((0, 1), (await unseen.Run(), await seen.Run()));
    }

    [Fact]
    public async Task A_failure_from_before_done_does_not_keep_the_card()
    {
        var failed = FailedRun("crd_done", _enteredDone.AddHours(-1), _enteredDone.AddMinutes(-30));
        var rig = new Rig(Card("crd_done", "Done", issueKey: null)) { Runs = [failed] };
        _ = await rig.Store.Insert(Stored(failed, seenAt: null), Token);

        Assert.Equal(1, await rig.Run());
    }

    [Fact]
    public async Task The_day_starts_again_with_a_run_that_ended_a_link_or_a_reply()
    {
        var hourAgo = _now.AddHours(-1);
        var card = Card("crd_done", "Done", issueKey: null);
        var ran = new Rig(card) { Runs = [FailedRun("crd_done", _enteredDone.AddMinutes(1), hourAgo) with { Status = RunWords.Of(WorkflowRunStatus.Succeeded) }] };
        var linked = new Rig(card) { History = [new BoardCardHistoryRow(card.Id, _board, 2, hourAgo, "human:cli", BoardCardChange.Linked, "session:s9")] };
        var replied = new Rig(card) { Replies = [new BoardCardReplyRow(card.Id, BoardReplyId.From("7c9e6679-7425-40de-944b-e07fc1f90ae7"), "human:cli", "LCH-1", "terminal", "target", 3, hourAgo, "yes")] };

        Assert.Equal((0, 0, 0), (await ran.Run(), await linked.Run(), await replied.Run()));
    }

    [Theory]
    [InlineData(SessionState.Running, 48, 0)]
    [InlineData(SessionState.Asking, 48, 0)]
    [InlineData(SessionState.Unknown, 48, 0)]   // nobody can say what it does
    [InlineData(SessionState.Idle, 1, 0)]       // its answer is an hour old
    [InlineData(SessionState.Idle, 48, 1)]
    public async Task A_done_card_stays_while_an_agent_works_on_it_and_for_a_day_after(SessionState state, int hours, int archived)
    {
        var rig = new Rig(Card("crd_done", "Done", issueKey: null)) { Links = [Link("crd_done")] };
        rig.Sessions.Publish(new SessionSnapshot([Session(state, _now.AddHours(-hours))], [], [], _now));

        Assert.Equal(archived, await rig.Run());
    }

    [Fact]
    public async Task A_done_card_stays_while_an_agent_named_after_its_issue_runs()
    {
        var rig = new Rig(Card("crd_named", "Done", "FRN-8949"), Card("crd_other", "Done", "FRN-1"));
        rig.Sessions.Publish(new SessionSnapshot([Session(SessionState.Running, _now) with { Title = "FRN-8949 census cap" }], [], [], _now));

        Assert.Equal(1, await rig.Run());

        Assert.Equal([("crd_other", "Done", true)], rig.Moved);
    }

    [Fact]
    public async Task Without_a_fresh_look_at_the_sessions_no_card_is_archived()
    {
        var rig = new Rig(Card("crd_done", "Done", issueKey: null), Card("crd_closed", "To Do", "GH-1")) { Closed = ["GH-1"] };
        rig.Sessions.Publish(new SessionSnapshot([], [], [], _now.AddMinutes(-5)));

        Assert.Equal(1, await rig.Run());

        Assert.Equal([("crd_closed", "Done", false)], rig.Moved);   // the move to Done needs no look at the sessions
    }

    [Fact]
    public async Task A_done_card_with_a_pr_leaves_only_when_a_stored_record_says_the_pr_closed()
    {
        var card = Card("crd_done", "Done", issueKey: null) with { PrimaryPr = "Acme/app#7" };
        var unknown = new Rig(card);
        var merged = new Rig(card);
        _ = merged.Pulls.Answer(("acme/app#7", true));
        var untrusted = new Rig(card, Card("crd_no_pr", "Done", issueKey: null));
        _ = untrusted.Pulls.Untrusted();

        Assert.Equal((0, 1, 1), (await unknown.Run(), await merged.Run(), await untrusted.Run()));
        Assert.Equal([("crd_no_pr", "Done", true)], untrusted.Moved);
    }

    [Fact]
    public async Task A_card_that_changed_since_the_read_stays()
    {
        var card = Card("crd_changed", "Done", issueKey: null);
        var moved = new Rig(card) { Fresh = c => c with { Version = 2 } };
        var noted = new Rig(card) { Fresh = c => c with { UpdatedAt = _now } };   // a notes edit keeps the version

        Assert.Equal((0, 0), (await moved.Run(), await noted.Run()));

        Assert.Empty(moved.Writer.Moves);
        Assert.Empty(noted.Writer.Moves);
    }

    [Fact]
    public async Task A_card_that_changes_during_the_write_is_skipped_and_the_others_go()
    {
        var rig = new Rig(Card("crd_a", "Done", issueKey: null), Card("crd_b", "Done", issueKey: null));
        rig.Writer.Conflicts = "crd_a";

        Assert.Equal(1, await rig.Run());

        Assert.All(rig.Writer.Moves, static m => Assert.Equal(1, m.Version));   // the version it decided on, so a later change refuses the write
    }

    [Fact]
    public async Task A_last_column_with_another_name_is_cleared_only_of_closed_issues()
    {
        var rig = new Rig(Card("crd_open", "Live", "GH-1"), Card("crd_no_key", "Live", issueKey: null), Card("crd_closed", "Live", "GH-2"))
        {
            Columns = ["To Do", "Live"],
            Closed = ["GH-2"],
        };

        Assert.Equal(1, await rig.Run());

        Assert.Equal([("crd_closed", "Live", true)], rig.Moved);
    }

    [Fact]
    public async Task GitHubClosedIssueReader_marks_only_explicitly_closed_issues_and_fails_open_on_errors()
    {
        var store = new FakeConnectionStore([ConnectedGitHub()]);
        var creds = new FakeConnectionCredentials("ghp_test_token");
        using var handler = new StubHttpHandler(req => req.RequestUri?.AbsolutePath switch
        {
            "/repos/jthorare/agentic-workflow/issues/5512" => JsonResponse(HttpStatusCode.OK, "{\"state\":\"closed\"}"),
            "/repos/jthorare/agentic-workflow/issues/5430" => JsonResponse(HttpStatusCode.OK, "{\"state\":\"open\"}"),
            "/repos/jthorare/agentic-workflow/issues/9999" => JsonResponse(HttpStatusCode.NotFound, "{}"),
            _ => JsonResponse(HttpStatusCode.InternalServerError, "{}"),
        });
        using var http = new HttpClient(handler);
        var reader = new GitHubClosedIssueReader(store, http, creds, TimeProvider.System);

        var result = await reader.Closed(
            [
                new BoardIssueRef("GH-5512", "jthorare/agentic-workflow"),
                new BoardIssueRef("GH-5430", "jthorare/agentic-workflow"),
                new BoardIssueRef("GH-9999", "jthorare/agentic-workflow"),
                new BoardIssueRef("GH-5515", Repo: null),
            ],
            Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(["GH-5512"], result.Value.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task GitHubClosedIssueReader_reads_an_issues_title_and_gives_none_without_one()   // GH-5952
    {
        using var handler = new StubHttpHandler(req => req.RequestUri?.AbsolutePath switch
        {
            "/repos/acme/app/issues/34" => JsonResponse(HttpStatusCode.OK, "{\"title\":\"Crash on start\",\"state\":\"open\"}"),
            _ => JsonResponse(HttpStatusCode.NotFound, "{}"),
        });
        using var http = new HttpClient(handler);
        var reader = new GitHubClosedIssueReader(new FakeConnectionStore([ConnectedGitHub()]), http, new FakeConnectionCredentials("ghp_test_token"), TimeProvider.System);

        var found = await reader.Title(new BoardIssueRef("GH-34", "acme/app"), Token);
        var missing = await reader.Title(new BoardIssueRef("GH-35", "acme/app"), Token);
        var noRepo = await reader.Title(new BoardIssueRef("GH-34", Repo: null), Token);

        Assert.Equal(("Crash on start", null, null), (found, missing, noRepo));
    }

    [Fact]
    public async Task GitHubClosedIssueReader_gives_up_on_a_github_that_does_not_answer_within_a_few_seconds()   // GH-5952
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        using var handler = new SilentHttpHandler();
        using var http = new HttpClient(handler);
        var reader = new GitHubClosedIssueReader(new FakeConnectionStore([ConnectedGitHub()]), http, new FakeConnectionCredentials("ghp_test_token"), clock);

        var title = reader.Title(new BoardIssueRef("GH-34", "acme/app"), Token).AsTask();
        await handler.Asked.Task.WaitAsync(Token);
        Assert.False(title.IsCompleted);
        clock.Advance(GitHubClosedIssueReader.AnswerLimit);

        Assert.Null(await title.WaitAsync(Token));
        Assert.InRange(GitHubClosedIssueReader.AnswerLimit, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));
    }

    [Theory]   // issue 6181
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"repository\":{\"issue\":{\"body\":\"Steps\",\"lastEditedAt\":null,\"author\":{\"__typename\":\"User\",\"login\":\"writer\"},\"editor\":null}}}}", IssueBodyStatus.Read, "Steps")]
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"repository\":{\"issue\":{\"body\":\"\",\"lastEditedAt\":null,\"author\":{\"__typename\":\"User\",\"login\":\"writer\"},\"editor\":null}}}}", IssueBodyStatus.Read, "")]
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"repository\":{\"issue\":null}},\"errors\":[{\"type\":\"NOT_FOUND\"}]}", IssueBodyStatus.Missing, "")]
    [InlineData(HttpStatusCode.OK, "{\"errors\":[{\"type\":\"RATE_LIMITED\"}]}", IssueBodyStatus.Unreachable, "")]
    [InlineData(HttpStatusCode.Forbidden, "{}", IssueBodyStatus.Unreachable, "")]
    [InlineData(HttpStatusCode.BadGateway, "{}", IssueBodyStatus.Unreachable, "")]
    [InlineData(HttpStatusCode.OK, "not json", IssueBodyStatus.Unreachable, "")]
    public async Task GitHubClosedIssueReader_reads_an_issues_text_or_says_why_not(HttpStatusCode code, string json, IssueBodyStatus status, string text)
    {
        using var handler = new StubHttpHandler(req => req.RequestUri!.AbsolutePath == "/graphql" ? JsonResponse(code, json) : Permission(req));
        using var http = new HttpClient(handler);
        var reader = new GitHubClosedIssueReader(new FakeConnectionStore([ConnectedGitHub()]), http, new FakeConnectionCredentials("ghp_test_token"), TimeProvider.System);

        var read = await reader.Body(new BoardIssueRef("GH-34", "acme/app"), Token);

        Assert.Equal(new IssueBodyRead(status, text), read);
    }

    [Theory]   // issue 6181: the text reaches a workflow only from a writer of the repo or a login the profile names
    [InlineData("User:writer", null, false, IssueBodyStatus.Read)]
    [InlineData("User:stranger", null, false, IssueBodyStatus.UntrustedAuthor)]
    [InlineData(null, null, false, IssueBodyStatus.UntrustedAuthor)]
    [InlineData("User:unknown", null, false, IssueBodyStatus.UntrustedAuthor)]
    [InlineData("User:Named", null, false, IssueBodyStatus.Read)]
    [InlineData("Bot:helper", null, false, IssueBodyStatus.Read)]
    [InlineData("Bot:writer", null, false, IssueBodyStatus.UntrustedAuthor)]
    [InlineData("User:writer", "User:stranger", true, IssueBodyStatus.UntrustedAuthor)]
    [InlineData("User:writer", "User:maintainer", true, IssueBodyStatus.Read)]
    [InlineData("User:writer", null, true, IssueBodyStatus.UntrustedAuthor)]
    public async Task GitHubClosedIssueReader_gives_the_text_only_when_its_author_and_last_editor_are_trusted(string? author, string? editor, bool edited, IssueBodyStatus status)
    {
        var issue = "{\"data\":{\"repository\":{\"issue\":{\"body\":\"Steps\",\"lastEditedAt\":" + (edited ? "\"2026-01-02T00:00:00Z\"" : "null")
            + ",\"author\":" + Actor(author) + ",\"editor\":" + Actor(editor) + "}}}}";
        using var handler = new StubHttpHandler(req => req.RequestUri!.AbsolutePath == "/graphql" ? JsonResponse(HttpStatusCode.OK, issue) : Permission(req));
        using var http = new HttpClient(handler);
        var profile = new SindriProfile(1, "t", Boards: new BoardSettings { TrustedIssueAuthors = [null!, " ", "named", "helper[bot]"] });
        var profiles = new InMemoryProfiles { Live = new LoadedProfile(profile, ProfileHash.From(new string('a', 64)), "/p.yaml") };
        var reader = new GitHubClosedIssueReader(new FakeConnectionStore([ConnectedGitHub()]), http, new FakeConnectionCredentials("ghp_test_token"), TimeProvider.System, profiles);

        var read = await reader.Body(new BoardIssueRef("GH-34", "acme/app"), Token);

        Assert.Equal(new IssueBodyRead(status, status == IssueBodyStatus.Read ? "Steps" : string.Empty), read);
    }

    private static string Actor(string? actor) =>
        actor is null ? "null" : "{\"__typename\":\"" + actor[..actor.IndexOf(':', StringComparison.Ordinal)] + "\",\"login\":\"" + actor[(actor.IndexOf(':', StringComparison.Ordinal) + 1)..] + "\"}";

    // what GitHub answers about a login's access to acme/app; a login it doesn't know about is a 404
    private static HttpResponseMessage Permission(HttpRequestMessage request) => request.RequestUri!.AbsolutePath switch
    {
        "/repos/acme/app/collaborators/writer/permission" => JsonResponse(HttpStatusCode.OK, "{\"permission\":\"write\"}"),
        "/repos/acme/app/collaborators/maintainer/permission" => JsonResponse(HttpStatusCode.OK, "{\"permission\":\"admin\"}"),
        "/repos/acme/app/collaborators/stranger/permission" => JsonResponse(HttpStatusCode.OK, "{\"permission\":\"read\"}"),
        _ => JsonResponse(HttpStatusCode.NotFound, "{}"),
    };

    [Fact]   // issue 6181
    public async Task GitHubClosedIssueReader_tells_no_account_no_issue_and_no_answer_apart()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        using var handler = new SilentHttpHandler();
        using var http = new HttpClient(handler);
        var signedOut = new GitHubClosedIssueReader(new FakeConnectionStore([]), http, new FakeConnectionCredentials("ghp_test_token"), clock);
        var reader = new GitHubClosedIssueReader(new FakeConnectionStore([ConnectedGitHub()]), http, new FakeConnectionCredentials("ghp_test_token"), clock);

        var noAccount = await signedOut.Body(new BoardIssueRef("GH-34", "acme/app"), Token);
        var noIssue = await reader.Body(new BoardIssueRef("GH-34", Repo: null), Token);
        var silent = reader.Body(new BoardIssueRef("GH-34", "acme/app"), Token).AsTask();
        await handler.Asked.Task.WaitAsync(Token);
        clock.Advance(GitHubClosedIssueReader.AnswerLimit);

        Assert.Equal(
            (IssueBodyStatus.NoAccount, IssueBodyStatus.NoIssue, IssueBodyStatus.Unreachable),
            (noAccount.Status, noIssue.Status, (await silent.WaitAsync(Token)).Status));
    }

    private static BoardCardRow Card(string id, string column, string? issueKey) =>
        new(BoardCardId.From(id), _board, column, $"Title {id}", issueKey, PrimaryPr: null, HandsOff: false, Version: 1, _enteredDone, BoardCardIds.Local(id));

    private static SessionLinkRow Link(string card) => new(SessionId.From("s1"), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From(card), _now);

    private static ObservedSession Session(SessionState state, DateTimeOffset since) => new(new SessionRef(AgentId.From("claude-code"), SessionId.From("s1")), 1, 1, state, default, since);

    private static WorkflowRunRow FailedRun(string card, DateTimeOffset startedAt, DateTimeOffset endedAt) =>
        ActiveRun(card) with { Status = RunWords.Of(WorkflowRunStatus.Failed), StartedAt = startedAt, EndedAt = endedAt };

    private static WorkflowRun Stored(WorkflowRunRow run, DateTimeOffset? seenAt) =>
        new(run.Id, run.WorkflowId, run.Revision, run.Trigger, WorkflowRunStatus.Failed, Outputs: null, Error: "boom", ItemId: null, run.StartedAt, run.EndedAt, SeenAt: seenAt);

    private static WorkflowRunRow ActiveRun(string cardId) =>
        new(
            WorkflowRunId.From("stage-todo-design@1:1"),
            WorkflowId.From("WF-00000000000000000000000000000001"),
            Revision: 1,
            Trigger: "{\"payload\":{\"cardId\":\"" + cardId + "\"}}",
            Status: RunWords.Of(WorkflowRunStatus.Running),
            Error: null,
            StartedAt: DateTimeOffset.UnixEpoch,
            EndedAt: null,
            LastNodeId: null,
            ItemId: null,
            Sequence: 1);

    private static Connection ConnectedGitHub() =>
        new(
            ConnectionName.Parse("github:me").Value,
            ConnectionKind.OAuth,
            "github",
            new Dictionary<string, string>(StringComparer.Ordinal),
            SecretPointer: null,
            ConnectionStatus.Connected,
            StatusReason: null,
            CreatedBy: "test",
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            LastRefreshedAt: DateTimeOffset.UnixEpoch);

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>One pass of the sweep over a board, its cards and what the box knows about them.</summary>
    private sealed class Rig(params BoardCardRow[] cards)
    {
        public IReadOnlyList<string> Columns { get; init; } = ["Backlog", "To Do", "In Progress", "Done"];
        public IReadOnlyList<string> Closed { get; init; } = [];
        public IReadOnlyList<WorkflowRunRow> Runs { get; init; } = [];
        public IReadOnlyList<SessionLinkRow> Links { get; init; } = [];
        public IReadOnlyList<BoardCardHistoryRow> History { get; init; } = [];
        public IReadOnlyList<BoardCardReplyRow> Replies { get; init; } = [];
        public Func<BoardCardRow, BoardCardRow> Fresh { get; init; } = static card => card;
        public FakeOpenPrIndex Pulls { get; } = new();
        public InMemoryWorkflowRunStore Store { get; } = new(new FakeTimeProvider(_now));
        public InMemorySessionSnapshot Sessions { get; } = LookedAt(_now);
        public FakeClosedIssueIndex Index => field ??= new FakeClosedIssueIndex(Closed);
        public RecordingBoardCards Writer { get; } = new();
        public IEnumerable<(string Card, string Column, bool Archive)> Moved => Writer.Moves.Select(static m => (m.Card.Value, m.Column, m.Archive)).OrderBy(static m => m.Value, StringComparer.Ordinal);

        public async Task<int> Run()
        {
            var board = new BoardRow(_board, "Roadmap", Columns, "jthorare/agentic-workflow", DateTimeOffset.UnixEpoch);
            BoardCardHistoryRow[] history = [.. cards.Select(static c => new BoardCardHistoryRow(c.Id, _board, 1, c.UpdatedAt, "human:cli", BoardCardChange.Added, Column: c.Column)), .. History];
            var other = board with { Id = _otherBoard, Repo = "acme/other" };
            var views = new StubViewReader([board, other], cards, Runs, Links) { History = history, Replies = Replies };
            var resting = new BoardRestingCards(views, Pulls, Store, Sessions, new FakeTimeProvider(_now));
            return (await new BoardClosedIssueSweep(views, Index, Writer, new CardsGate([.. cards.Select(Fresh)]), resting).Run(Token)).Value;
        }

        private static InMemorySessionSnapshot LookedAt(DateTimeOffset at)
        {
            var sessions = new InMemorySessionSnapshot();
            sessions.Publish(new SessionSnapshot([], [], [], at));
            return sessions;
        }
    }

    private sealed class StubViewReader(
        IReadOnlyList<BoardRow> boards,
        IReadOnlyList<BoardCardRow> cards,
        IReadOnlyList<WorkflowRunRow> runs,
        IReadOnlyList<SessionLinkRow> links) : IViewReader
    {
        public IReadOnlyList<BoardCardHistoryRow> History { get; init; } = [];
        public IReadOnlyList<BoardCardReplyRow> Replies { get; init; } = [];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class =>
            view switch
            {
                ViewNames.Boards => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)boards)),
                ViewNames.BoardCards => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)cards)),
                ViewNames.WorkflowRuns => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)runs)),
                ViewNames.SessionLinks => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)links)),
                _ => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([])),
            };

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken) where TRow : class =>
            (view, column) switch
            {
                (ViewNames.BoardCardHistory, ViewColumn.Card) => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. History.Where(r => string.Equals(r.Card.Value, value, StringComparison.Ordinal)).Cast<TRow>()])),
                (ViewNames.BoardCardReplies, ViewColumn.Card) => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. Replies.Where(r => string.Equals(r.Card.Value, value, StringComparison.Ordinal)).Cast<TRow>()])),
                _ => throw new NotSupportedException(),
            };

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeClosedIssueIndex(IEnumerable<string> closed) : IClosedIssueIndex
    {
        private readonly HashSet<string> _closed = new(closed, StringComparer.OrdinalIgnoreCase);

        public List<BoardIssueRef> Asked { get; } = [];

        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken)
        {
            Asked.AddRange(issues);
            IReadOnlySet<string> found = new HashSet<string>(issues.Where(i => _closed.Contains(i.Key) || _closed.Contains(i.Repo + " " + i.Key)).Select(static i => i.Key), StringComparer.OrdinalIgnoreCase);
            return ValueTask.FromResult(Results.Success(found));
        }
    }

    private sealed class RecordingBoardCards : IBoardCards
    {
        public List<BoardCardMoving> Moves { get; } = [];
        public string? Conflicts { get; set; }

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken)
        {
            Moves.Add(move);
            if (string.Equals(move.Card.Value, Conflicts, StringComparison.Ordinal))
            {
                return ValueTask.FromResult<Result<BoardCardWritten>>(SindriErrors.CardConflict.With("it changed"));
            }

            var card = new BoardCardRow(move.Card, BoardId.From("brd_roadmap"), move.Column, "Title", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 2, DateTimeOffset.UnixEpoch, BoardCardIds.Local(move.Card.Value)) { Archived = move.Archive };
            return ValueTask.FromResult(Results.Success(new BoardCardWritten(card, Sequence: 1, Changed: true)));
        }

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CardsGate(IReadOnlyList<BoardCardRow> fresh) : ICardAutomationGate
    {
        public ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> work, CancellationToken cancellationToken) =>
            work(fresh.Single(c => c.Id == card), cancellationToken);
        public ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> work, CancellationToken cancellationToken) => work(cancellationToken);
    }

    private sealed class FakeConnectionStore(IReadOnlyList<Connection> rows) : IConnectionStore
    {
        public ValueTask<Result<IReadOnlyList<Connection>>> List(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(rows));
        public ValueTask<Result<Connection>> Get(ConnectionName name, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<Unit>> Upsert(Connection connection, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<Unit>> Insert(Connection connection, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<Unit>> Update(Connection connection, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<Result<bool>> Remove(ConnectionName name, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeConnectionCredentials(string? token) : IConnectionCredentials
    {
        public string? TokenOf(Connection connection) => token;
        public string? TokenFor(string preset, string? profilePointer) => token;
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }

    // a server that takes the request and never answers it
    private sealed class SilentHttpHandler : HttpMessageHandler
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var silence = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = Asked.TrySetResult();
            return await silence.Task.WaitAsync(cancellationToken);
        }
    }
}
