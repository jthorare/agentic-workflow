using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Connections.GitHub;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

[Lane(TestLane.Unit)]
public sealed class BoardClosedIssueSweepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Archives_closed_github_and_linear_cards_while_leaving_open_handsoff_and_active_run_cards_alone()
    {
        var board = new BoardRow(BoardId.From("brd_roadmap"), "Roadmap", ["Backlog", "To Do", "In Progress", "Done"], "jthorare/agentic-workflow", DateTimeOffset.UnixEpoch);
        BoardCardRow[] cards =
        [
            Card(board.Id, "crd_gh_closed", "Backlog", "GH-5512", handsOff: false),
            Card(board.Id, "crd_gh_open", "To Do", "GH-5430", handsOff: false),
            Card(board.Id, "crd_lin_closed", "In Progress", "FRN-8949", handsOff: false),
            Card(board.Id, "crd_handsoff", "Backlog", "GH-5513", handsOff: true),
            Card(board.Id, "crd_running", "To Do", "GH-5514", handsOff: false),
            Card(board.Id, "crd_archived", "Done", "GH-5515", handsOff: false) with { Archived = true },
        ];
        var views = new StubViewReader([board], cards, [ActiveRun("crd_running")]);
        var index = new FakeClosedIssueIndex(["GH-5512", "FRN-8949", "GH-5513", "GH-5514", "GH-5515"]);
        var writer = new RecordingBoardCards();

        var result = await new BoardClosedIssueSweep(views, index, writer, new PassThroughGate()).Run(Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
        Assert.Equal(
            [("crd_gh_closed", "Done", true, true), ("crd_lin_closed", "Done", true, true)],
            writer.Moves.Select(static m => (m.Card.Value, m.Column, m.Archive, m.Automated)).OrderBy(static x => x.Value, StringComparer.Ordinal));
        Assert.DoesNotContain(index.Asked, static r => string.Equals(r.Key, "GH-5513", StringComparison.Ordinal));
        Assert.DoesNotContain(index.Asked, static r => string.Equals(r.Key, "GH-5514", StringComparison.Ordinal));
        Assert.DoesNotContain(index.Asked, static r => string.Equals(r.Key, "GH-5515", StringComparison.Ordinal));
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

    private static BoardCardRow Card(BoardId board, string id, string column, string issueKey, bool handsOff) =>
        new(BoardCardId.From(id), board, column, $"Title {issueKey}", issueKey, PrimaryPr: null, handsOff, Version: 1, DateTimeOffset.UnixEpoch, BoardCardIds.Local(id));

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

    private sealed class StubViewReader(
        IReadOnlyList<BoardRow> boards,
        IReadOnlyList<BoardCardRow> cards,
        IReadOnlyList<WorkflowRunRow> runs) : IViewReader
    {
        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class =>
            view switch
            {
                ViewNames.Boards => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)boards)),
                ViewNames.BoardCards => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)cards)),
                ViewNames.WorkflowRuns => ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)runs)),
                _ => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([])),
            };

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken) where TRow : class => throw new NotSupportedException();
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
            IReadOnlySet<string> found = new HashSet<string>(issues.Select(static i => i.Key).Where(_closed.Contains), StringComparer.OrdinalIgnoreCase);
            return ValueTask.FromResult(Results.Success(found));
        }
    }

    private sealed class RecordingBoardCards : IBoardCards
    {
        public List<BoardCardMoving> Moves { get; } = [];

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken)
        {
            Moves.Add(move);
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

    private sealed class PassThroughGate : ICardAutomationGate
    {
        public ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> work, CancellationToken cancellationToken) =>
            work(new BoardCardRow(card, BoardId.From("brd_roadmap"), "Backlog", "Title", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, DateTimeOffset.UnixEpoch, BoardCardIds.Local(card.Value)), cancellationToken);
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
