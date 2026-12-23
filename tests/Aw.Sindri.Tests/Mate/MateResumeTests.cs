using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>
/// The Mate's conversation across starts (issue 5966): a restart resumes the last conversation with the agent's own resume command, a start that can't
/// resume begins a new conversation and says why, a resume whose agent ends at once is followed by one new conversation, and 'fresh' asks for a new one.
/// </summary>
public sealed class MateResumeTests : IDisposable
{
    private const string Uuid = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$";
    private const string Last = "0a1b2c3d-0000-4000-8000-00000000000a";

    private static readonly AgentEntry _claude = new(AgentId.From("claude-code"), Label: "Claude Code", Bin: "claude", ProcessName: "claude", Transcripts: null, Resume: ["{bin}", "--resume", "{sessionId}"])
    {
        Open = ["{bin}", "--session-id", "{sessionId}", "-n", "{name}", "{seed}"],
        SessionIdMode = SessionIdMode.PreChosenUuid,
        SessionIdPattern = Uuid,
    };

    private static readonly AgentEntry _codex = new(AgentId.From("codex"), Label: "Codex", Bin: "codex", ProcessName: "codex", Transcripts: null, Resume: ["{bin}", "resume", "{sessionId}"])
    {
        Open = ["{bin}", "-C", "{cwd}", "{seed}"],
        SessionIdMode = SessionIdMode.Reported,
        SessionIdPattern = Uuid,
    };

    private static readonly AgentEntry _antigravity = new(AgentId.From("antigravity"), Label: "Antigravity", Bin: "agy", ProcessName: "agy", Transcripts: null, Resume: ["{bin}", "--conversation", "{sessionId}"])
    {
        Open = ["{bin}", "--prompt-interactive", "{seed}"],
        SessionIdMode = SessionIdMode.Reported,
        SessionIdPattern = Uuid,
    };

    private readonly string _home = Directory.CreateTempSubdirectory("aw-mate-resume-").FullName;
    private readonly FakeSessionHost _host = new();
    private readonly InMemoryMateRecordStore _records = new();
    private readonly MateLaunchRegistry _launch;

    public MateResumeTests()
    {
        _launch = new MateLaunchRegistry(new LauncherOptions(_home));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static InMemoryProfiles ProfileWith(string target) => new()
    {
        Live = new LoadedProfile(
            new SindriProfile(1, "owner", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From(target)))),
            ProfileHash.From(new string('a', 64)),
            "/tmp/profile.yaml"),
    };

    private MateStarter Starter(string target = "claude-code") =>
        new(new MateFolder(new FakeSindriHome(_home)), _launch, new FixedAgentCatalog(_claude, _codex, _antigravity), new FakeEnvironment(), _host, rexHost: null, ProfileWith(target));

    private static MateRecord Ran(string agent, string? conversation = Last) =>
        new(Wanted: true, AgentId.From(agent), conversation is null ? null : SessionId.From(conversation));

    private RestartMateService Restart(ISessionPanes? panes = null) =>
        MateServices.Restart(new MateSeat(_host, panes ?? _host), new FakeMateForwarder(port: 4242), Starter(), _records);

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_claude_conversation_gets_an_id_sindri_chose_so_it_can_be_resumed_later()
    {
        var started = await Starter().Start(4242, resume: null, Token);

        var argv = Assert.Single(_host.Started).Argv.ToList();
        var id = Assert.IsType<SessionId>(started.Value.Conversation);
        Assert.Equal(id.Value, argv[argv.IndexOf("--session-id") + 1]);
        Assert.Matches(Uuid, id.Value);
        Assert.Equal((true, AgentId.From("claude-code"), null), (started.Value.Wanted, started.Value.Agent, started.Value.Note));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-code", "--resume")]
    [InlineData("codex", "resume")]
    [InlineData("antigravity", "--conversation")]
    public async Task A_start_with_the_last_conversation_resumes_it_with_the_agents_own_command(string target, string flag)
    {
        var started = await Starter(target).Start(4242, Ran(target), Token);

        var argv = Assert.Single(_host.Started).Argv;
        string[] expected = [flag, Last];
        Assert.Equal(expected, argv.TakeLast(2).ToArray());
        Assert.DoesNotContain("--session-id", argv, StringComparer.Ordinal);
        Assert.Equal((SessionId.From(Last), null), (started.Value.Conversation, started.Value.Note));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_on_another_agent_than_the_last_begins_a_new_conversation_and_says_why()
    {
        var started = await Starter("codex").Start(4242, Ran("claude-code"), Token);

        Assert.DoesNotContain(Last, Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
        Assert.Null(started.Value.Conversation);
        Assert.StartsWith("This is a new conversation: the last one ran on claude-code", started.Value.Note, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData("pid-123-456")]
    public async Task A_last_conversation_with_no_usable_id_begins_a_new_one_and_says_why(string? conversation)
    {
        var started = await Starter("codex").Start(4242, Ran("codex", conversation), Token);

        Assert.Equal("codex", Assert.Single(_host.Started).Argv[0]);
        Assert.DoesNotContain("resume", _host.Started[0].Argv, StringComparer.Ordinal);
        Assert.StartsWith("This is a new conversation: ", started.Value.Note, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_restart_resumes_the_conversation_the_last_start_recorded()
    {
        var first = await Restart().Handle(new RestartMateRequest(), Token);
        var conversation = Assert.IsType<SessionId>(_records.Record?.Conversation);

        var second = await Restart().Handle(new RestartMateRequest(), Token);

        Assert.Equal(("running", null), (first.Value.State, first.Value.Note));
        Assert.Equal(("running", null), (second.Value.State, second.Value.Note));
        string[] expected = ["--resume", conversation.Value];
        Assert.Equal(expected, _host.Started[1].Argv.TakeLast(2).ToArray());
        Assert.Equal(new MateRecord(Wanted: true, AgentId.From("claude-code"), conversation), _records.Record);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fresh_restart_begins_a_new_conversation_without_a_note()
    {
        _records.Record = Ran("claude-code");

        var started = await Restart().Handle(new RestartMateRequest(Fresh: true), Token);

        var argv = Assert.Single(_host.Started).Argv;
        Assert.DoesNotContain("--resume", argv, StringComparer.Ordinal);
        Assert.Contains("--session-id", argv, StringComparer.Ordinal);
        Assert.Null(started.Value.Note);
        Assert.NotEqual(SessionId.From(Last), _records.Record?.Conversation);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resume_whose_agent_ends_at_once_is_followed_by_one_new_conversation_and_no_second_resume()
    {
        _records.Record = Ran("claude-code");

        var started = await Restart(new ResumeEnds(_host)).Handle(new RestartMateRequest(), Token);

        Assert.Equal(2, _host.Started.Count);
        Assert.Contains("--resume", _host.Started[0].Argv, StringComparer.Ordinal);
        Assert.DoesNotContain("--resume", _host.Started[1].Argv, StringComparer.Ordinal);
        Assert.Equal("running", started.Value.State);
        Assert.Equal("This is a new conversation: the last one could not be resumed, its agent ended at once.", started.Value.Note);
        Assert.Equal(started.Value.Note, _records.Record?.Note);
        Assert.NotEqual(SessionId.From(Last), _records.Record?.Conversation);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_whose_agent_is_gone_right_after_a_new_start_reads_stopped_and_the_start_does_not_end_its_record()
    {
        var started = await Restart(new AllEnd(_host)).Handle(new RestartMateRequest(Fresh: true), Token);

        _ = Assert.Single(_host.Started);
        Assert.Equal("stopped", started.Value.State);
        Assert.True(_records.Record?.Wanted);   // only the keeper's look records an ended Mate (review B2)
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resumed_agent_is_not_replaced_while_rex_does_not_answer()
    {
        _records.Record = Ran("claude-code");
        var seat = new MateSeat(_host, new ResumeEnds(_host), new QuietRex(presence: null));

        var started = await MateServices.Restart(seat, new FakeMateForwarder(port: 4242), Starter(), _records).Handle(new RestartMateRequest(), Token);

        Assert.False(started.IsError);
        _ = Assert.Single(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fresh_start_that_may_not_replace_begins_a_new_conversation_only_when_no_mate_runs()
    {
        _host.AnswersPresence = true;
        _records.Record = Ran("claude-code");

        var first = await Restart().Handle(new RestartMateRequest(OnlyIfStopped: true, Fresh: true), Token);
        var again = await Restart().Handle(new RestartMateRequest(OnlyIfStopped: true, Fresh: true), Token);

        Assert.Equal(("running", "running"), (first.Value.State, again.Value.State));
        Assert.DoesNotContain("--resume", Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resumed_agent_is_not_replaced_while_rex_does_not_answer()
    {
        _records.Record = Ran("claude-code");
        var seat = new MateSeat(_host, new ResumeEnds(_host), new QuietRex(presence: null));

        var started = await MateServices.Restart(seat, new FakeMateForwarder(port: 4242), Starter(), _records).Handle(new RestartMateRequest(), Token);

        Assert.False(started.IsError);
        _ = Assert.Single(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_watch_after_a_resume_is_timed_by_the_clock_not_by_its_steps()
    {
        var clock = new FakeTimeProvider();
        var rex = new QuietRex(presence: false) { OnFind = () => clock.Advance(TimeSpan.FromSeconds(10)) };

        _ = await Resume(new MateSeat(_host, _host, rex), clock);

        Assert.Equal(2, rex.Finds);   // one look in the watch, one after it
    }

    // A resume with the real settle time, on a clock the test moves.
    private async Task<Result<MateStatus>> Resume(MateSeat seat, FakeTimeProvider clock)
    {
        var runner = new MateRunner(seat, new FakeMateForwarder(port: 4242), Starter(), _records, clock, new MateStarts());
        var started = runner.Replace(Ran("claude-code"), Token).AsTask();
        while (!started.IsCompleted)
        {
            clock.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Yield();
        }

        return await started;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fresh_start_that_may_not_replace_begins_a_new_conversation_only_when_no_mate_runs()
    {
        _host.AnswersPresence = true;
        _records.Record = Ran("claude-code");

        var first = await Restart().Handle(new RestartMateRequest(OnlyIfStopped: true, Fresh: true), Token);
        var again = await Restart().Handle(new RestartMateRequest(OnlyIfStopped: true, Fresh: true), Token);

        Assert.Equal(("running", "running"), (first.Value.State, again.Value.State));
        Assert.DoesNotContain("--resume", Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_status_of_a_running_mate_carries_the_note_of_its_start()
    {
        _records.Record = Ran("codex");   // the Mate now starts on claude-code
        _ = await Restart().Handle(new RestartMateRequest(), Token);

        var status = await new GetMateService(new MateSeat(_host, _host), new FakeMateForwarder(port: 4242), new FixedCallerContextAccessor(A.Caller().Session().Build()), _records).Handle(new GetMateRequest(), Token);

        Assert.StartsWith("This is a new conversation: the last one ran on codex", status.Value.Note, StringComparison.Ordinal);
    }

    // The pane of a session whose agent was told to resume reads as ended; every other pane as the host says.
    private sealed class ResumeEnds(FakeSessionHost inner) : ISessionPanes
    {
        public string Socket => inner.Socket;

        public ValueTask<TmuxPaneId?> PaneId(HostRef host, CancellationToken cancellationToken) => inner.PaneId(host, cancellationToken);

        public ValueTask<bool?> Running(HostRef host, CancellationToken cancellationToken) =>
            inner.Started[^1].Argv.Contains("--resume", StringComparer.Ordinal) ? ValueTask.FromResult<bool?>(false) : inner.Running(host, cancellationToken);
    }

    private sealed class AllEnd(FakeSessionHost inner) : ISessionPanes
    {
        public string Socket => inner.Socket;

        public ValueTask<TmuxPaneId?> PaneId(HostRef host, CancellationToken cancellationToken) => inner.PaneId(host, cancellationToken);

        public ValueTask<bool?> Running(HostRef host, CancellationToken cancellationToken) => ValueTask.FromResult<bool?>(false);
    }
}
