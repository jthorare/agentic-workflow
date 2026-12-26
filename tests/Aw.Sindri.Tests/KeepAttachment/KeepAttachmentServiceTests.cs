using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.KeepAttachment;
using Aw.Sindri.Infrastructure.Attachments;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;
using A = Aw.Sindri.Testing.A;

namespace Aw.Sindri.Tests.KeepAttachment;

/// <summary>Issue 6083: the file is kept under a name Sindri makes, in the folder of whoever may read it.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class KeepAttachmentServiceTests : IDisposable
{
    private const string Card = "crd-7";
    private static readonly byte[] _png = [0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3];

    private readonly string _home = Directory.CreateTempSubdirectory("aw-attach-").FullName;
    private readonly InMemoryWorkflowRunStore _runs = new(new FakeTimeProvider());
    private readonly Views _views = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private KeepAttachmentService Service(CallerContextBuilder? caller = null) =>
        new(new FixedCallerContextAccessor((caller ?? new CallerContextBuilder().Human()).Build()), new OneCard(), _views, _runs, new FileAttachmentStore(_home));

    private async Task<Result<KeepAttachmentResponse>> Keep(string? card = null, string? session = null, string? name = "shot.png", byte[]? bytes = null) =>
        await Service().Handle(new KeepAttachmentRequest(card, session, name, bytes ?? _png), Token);

    private string Folder(string owner) => Path.Combine(_home, "attachments", owner);

    [Fact]
    public async Task A_file_for_a_card_is_kept_in_the_cards_folder_for_the_owner_only()
    {
        var kept = await Keep(card: Card);

        Assert.True(kept.IsSuccess, kept.IsError ? kept.Error.Message : null);
        Assert.Equal(Path.Combine(Folder(Card), kept.Value.Id.Value + ".png"), kept.Value.Path);
        Assert.Equal(_png, await File.ReadAllBytesAsync(kept.Value.Path, Token));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(kept.Value.Path));
        string[] folders = [Folder(Card), Path.Combine(_home, "attachments")];
        Assert.All(folders, static folder =>
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(folder)));
    }

    [Theory]
    [InlineData("a\nrm -rf .png\r\n")]
    [InlineData("../../x.sh; true")]
    [InlineData("\u001b[201~\n.txt")]
    public async Task Name_with_a_line_break_types_no_second_line(string name)
    {
        var kept = await Keep(name: name, bytes: [1, 2, 3]);

        Assert.True(kept.IsSuccess);
        Assert.Matches("^att_[0-9a-f]{32}\\.[a-z0-9]{1,8}$", Path.GetFileName(kept.Value.Path));
        Assert.Equal(Folder("mate"), Path.GetDirectoryName(kept.Value.Path), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData((20 * 1024 * 1024) + 1)]
    public async Task File_over_20_MB_is_refused_and_nothing_is_written(int length)
    {
        var kept = await Keep(bytes: new byte[length]);

        Assert.Equal(SindriErrors.InvalidInput.Code, kept.Error.Code);
        Assert.False(Directory.Exists(Path.Combine(_home, "attachments")));
    }

    [Fact]
    public async Task An_agent_session_is_refused()
    {
        var kept = await Service(new CallerContextBuilder()).Handle(new KeepAttachmentRequest(Card, Session: null, "a.png", _png), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, kept.Error.Code);
    }

    [Fact]
    public async Task An_unknown_card_is_refused()
    {
        var kept = await Keep(card: "crd-none");

        Assert.Equal(SindriErrors.CardNotFound.Code, kept.Error.Code);
    }

    [Fact]
    public async Task A_session_of_a_launch_whose_run_works_for_a_card_gets_that_cards_folder()
    {
        var launch = LaunchId.From("LCH-" + new string('c', 32));
        var run = WorkflowRunId.Of(WorkflowSlug.From("card-flow"), 1, 1);
        var now = KnownInstants.Epoch;
        _ = await _runs.Insert(new WorkflowRun(run, WorkflowId.From("WF-" + new string('d', 32)), 1, "{\"kind\":\"manual\",\"payload\":{\"cardId\":\"crd-9\"}}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, now, EndedAt: null), Token);
        _views.Launch = Row(launch, new LaunchStep { Run = run.Value });

        var kept = await Keep(session: "claude-code/snd-" + launch.Value);

        Assert.Equal(Folder("crd-9"), Path.GetDirectoryName(kept.Value.Path), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_launch_that_works_for_no_card_has_its_own_folder()
    {
        var launch = LaunchId.From("LCH-" + new string('e', 32));
        _views.Launch = Row(launch, new LaunchStep());

        var kept = await Keep(session: "claude-code/snd-" + launch.Value);

        Assert.Equal(Folder(launch.Value), Path.GetDirectoryName(kept.Value.Path), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_session_started_by_hand_gets_the_folder_of_the_card_it_is_linked_to_else_the_mates()
    {
        _views.Link = new SessionLinkRow(SessionId.From("hand-1"), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From(Card), KnownInstants.Epoch);

        var linked = await Keep(session: "claude-code/hand-1");
        var loose = await Keep(session: "claude-code/hand-2");

        Assert.Equal(Folder(Card), Path.GetDirectoryName(linked.Value.Path), StringComparer.Ordinal);
        Assert.Equal(Folder("mate"), Path.GetDirectoryName(loose.Value.Path), StringComparer.Ordinal);
    }

    private static LaunchRow Row(LaunchId launch, LaunchStep step) => new(
        launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "engine", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: null, ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null,
        step, Sequence: 1);

    private sealed class OneCard : IBoardCards
    {
        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<BoardCardDetail?>(string.Equals(card.Value, Card, StringComparison.Ordinal)
                ? new BoardCardDetail(new BoardCardRow(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch), [], [])
                : null));

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Views that hold at most one launch and one session link.</summary>
    private sealed class Views : IViewReader
    {
        public LaunchRow? Launch { get; set; }

        public SessionLinkRow? Link { get; set; }

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class
        {
            object?[] rows = [Launch, Link];
            return ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. rows.OfType<TRow>()]));
        }

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
