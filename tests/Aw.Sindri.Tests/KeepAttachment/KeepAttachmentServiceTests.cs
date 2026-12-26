using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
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
    private readonly Fleet _fleet = new();
    private readonly Screen _screen = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private KeepAttachmentService Service(CallerContextBuilder? caller = null) =>
        new(new FixedCallerContextAccessor((caller ?? new CallerContextBuilder().Human()).Build()), new OneCard("crd-7", "crd-9", "mate", "LCH-1"), _views, _runs, _fleet, _screen, new FileAttachmentStore(_home));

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
        _ = await _runs.Insert(new WorkflowRun(run, WorkflowId.From("WF-" + new string('d', 32)), 1, "{\"kind\":\"board_binding\",\"boardCard\":\"crd-9\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, now, EndedAt: null), Token);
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

    [Theory]
    [InlineData("""{"kind":"manual","payload":{"cardId":"crd-7"}}""")]
    [InlineData("""{"kind":"manual","launchCard":"crd-7"}""")]
    [InlineData("""{"kind":"manual","boardCard":"mate"}""")]
    [InlineData("""{"kind":"manual","boardCard":"LCH-1"}""")]
    [InlineData("""{"kind":"manual","boardCard":"crd-none"}""")]
    public async Task A_run_Sindri_put_on_no_card_has_the_launchs_own_folder(string trigger)
    {
        var launch = LaunchId.From("LCH-" + new string('f', 32));
        var run = WorkflowRunId.Of(WorkflowSlug.From("card-flow"), 1, 2);
        _ = await _runs.Insert(new WorkflowRun(run, WorkflowId.From("WF-" + new string('d', 32)), 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null), Token);
        _views.Launch = Row(launch, new LaunchStep { Run = run.Value });

        var kept = await Keep(session: "claude-code/snd-" + launch.Value);

        Assert.Equal(Folder(launch.Value), Path.GetDirectoryName(kept.Value.Path), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(HookState.Asking, true, true)]
    [InlineData(HookState.Idle, false, true)]
    [InlineData(HookState.Idle, true, false)]
    public async Task A_file_for_an_agent_that_is_asking_is_kept_and_its_path_held(HookState state, bool takesText, bool held)
    {
        _fleet.State = state;
        _screen.Takes = takesText;

        var kept = await Keep(session: "claude-code/hand-1");

        Assert.Equal(held, kept.Value.Held);
        Assert.True(File.Exists(kept.Value.Path));
    }

    [Fact]
    public async Task A_launched_agent_that_is_asking_under_its_own_session_id_has_its_path_held()
    {
        var launch = LaunchId.From("LCH-" + new string('9', 32));
        _views.Launch = Row(launch, new LaunchStep()) with { ReportedSessionId = SessionId.From("conv-9") };
        (_fleet.State, _fleet.Of) = (HookState.Asking, "conv-9");

        var kept = await Keep(session: "claude-code/snd-" + launch.Value);

        Assert.True(kept.Value.Held);
    }

    [Fact]
    public async Task A_path_stays_readable_through_attach_and_two_resumes_with_and_without_a_sandbox()
    {
        var conversation = SessionId.From("conv-2");
        LaunchRow Launched(char id, LaunchMode mode, int asked, long changed) => Row(LaunchId.From("LCH-" + new string(id, 32)), new LaunchStep()) with
        {
            Mode = mode,
            SessionId = conversation,
            RequestedAt = KnownInstants.Epoch.AddMinutes(asked),
            Sequence = changed,
        };

        var began = Launched('1', LaunchMode.Open, 0, 30);
        _views.Launch = began;
        var pasted = (await Keep(session: "claude-code/snd-" + began.Id.Value)).Value.Path;   // without a sandbox the agent opens this path as it is

        _views.Attached = Launched('2', LaunchMode.Attach, 1, 20);
        foreach (var (id, asked) in new[] { ('3', 2), ('4', 3) })
        {
            var resume = Launched(id, LaunchMode.Resume, asked, 25);
            _views.Resume = resume;
            var again = (await Keep(session: "claude-code/snd-" + resume.Id.Value)).Value.Path;
            Assert.Equal(Path.GetDirectoryName(pasted), Path.GetDirectoryName(again), StringComparer.Ordinal);

            var mounted = await LaunchAttachments.Folder(
                new LaunchAttachmentSources(new FileAttachmentStore(_home), _runs, _views, new OneCard()),
                new LaunchRequest(resume.Id, A.FirstItemId, AgentId.From("claude-code"), LaunchMode.Resume, Attended: true, _home, Instance: null, Worktree: null, Step: null, Run: null, conversation),
                Token);
            Assert.Equal(Path.GetDirectoryName(pasted), mounted, StringComparer.Ordinal);
        }
    }

    [Fact]
    public async Task A_resumed_conversation_keeps_the_folder_of_the_launch_that_began_it()
    {
        var (began, resumed) = (LaunchId.From("LCH-" + new string('a', 32)), LaunchId.From("LCH-" + new string('b', 32)));
        var conversation = SessionId.From("conv-1");
        _views.Launch = Row(began, new LaunchStep()) with { SessionId = conversation };
        _views.Resume = Row(resumed, new LaunchStep()) with { SessionId = conversation, RequestedAt = KnownInstants.Epoch.AddMinutes(1), Sequence = 2 };

        var kept = await Keep(session: "claude-code/snd-" + resumed.Value);

        Assert.Equal(Folder(began.Value), Path.GetDirectoryName(kept.Value.Path), StringComparer.Ordinal);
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

    internal sealed class OneCard(params string[] held) : IBoardCards
    {
        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<BoardCardDetail?>(held.Contains(card.Value, StringComparer.Ordinal)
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

    private sealed class Screen : IAgentScreen
    {
        public bool Takes { get; set; } = true;

        public ValueTask<bool> TakesText(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult(Takes);
    }

    private sealed class Fleet : IFleetStates
    {
        public HookState? State { get; set; }

        /// <summary>The one session id that has a state file; null for every session asked about.</summary>
        public string? Of { get; set; }

        public Result<IReadOnlyList<FleetStateFile>> Read(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Result<IReadOnlyList<FleetStateFile>> Read(IReadOnlyCollection<SessionRef> sessions, CancellationToken cancellationToken) =>
            Results.Success<IReadOnlyList<FleetStateFile>>(State is { } state ? [.. sessions.Where(s => Of is null || string.Equals(s.Id.Value, Of, StringComparison.Ordinal)).Select(s => new FleetStateFile(s.Provider, s.Id, state, KnownInstants.Epoch))] : []);

        public int Prune(IReadOnlyCollection<SessionRef> live, DateTimeOffset now) => throw new NotSupportedException();
    }

    /// <summary>Views that hold at most one launch and one session link.</summary>
    private sealed class Views : IViewReader
    {
        public LaunchRow? Launch { get; set; }

        public LaunchRow? Resume { get; set; }

        public LaunchRow? Attached { get; set; }

        public SessionLinkRow? Link { get; set; }

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class
        {
            object?[] rows = [Attached, Launch, Resume, Link];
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
