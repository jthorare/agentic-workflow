using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>agent_bind (boards spec D6): a session binds itself and only itself. The request has no session field; the session comes from the caller's launch, or from the one live fleet state file that records the caller's REX_BLOCK.</summary>
public sealed class BindAgentTests
{
    private const string Launch = "LCH-00000000000000000000000000000001";
    private static readonly SessionId _launched = SessionId.From("sess-launched");
    private static readonly SessionId _rexSession = SessionId.From("sess-rex");

    private readonly ViewsHarness _h = new();
    private readonly FakeFleetStates _fleet = new();
    private readonly FakeProcessTable _processes = new();
    private int _nextPid = 4000;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BindAgentService Service() => new(_h.Slice.Callers, new Launches(_launched), new RexBlockSessions(_fleet, _processes), _h.Views, _h.Slice.Held, _h.Slice.Store, _h.Slice.Events);

    private static FleetStateFile State(string session, string? rexBlock, HookState state = HookState.Idle) =>
        new(AgentId.From("codex"), SessionId.From(session), state, DateTimeOffset.UnixEpoch) { Env = rexBlock is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal) { ["REX_BLOCK"] = rexBlock } };

    /// <summary>A state file whose agent process is in the table: a live session.</summary>
    private FleetStateFile Live(string session, string? rexBlock, HookState state = HookState.Idle)
    {
        var pid = _nextPid++;
        _ = _processes.With(new ProcessEntry(pid, ParentPid: 1, "codex", Tty: 0, StartTicks: pid * 10L));
        return State(session, rexBlock, state) with { AgentPid = pid, AgentStartTicks = pid * 10L };
    }

    /// <summary>A state file as a session that exited without SessionEnd leaves it (Codex, a killed Claude): its state still says idle, its agent process is gone.</summary>
    private static FleetStateFile Dead(string session, string? rexBlock) => State(session, rexBlock) with { AgentPid = 3000, AgentStartTicks = 30_000 };

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, null, null)]
    [InlineData("aw-4916", null, null)]
    [InlineData(null, "owner/name#0", null)]
    [InlineData(null, "owner/name", null)]
    [InlineData(null, null, "a..b")]
    public void The_validator_wants_one_link_in_its_own_form(string? issue, string? pr, string? card) =>
        Assert.Equal(SindriErrors.InvalidInput.Code, new BindAgentValidator().Validate(new BindAgentRequest(issue, pr, card)).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public void The_validator_takes_each_link_and_refuses_a_flag_as_the_rex_block()
    {
        Assert.True(new BindAgentValidator().Validate(new BindAgentRequest("AW-4916", "jthorare/agentic-workflow#4916", "card-1", "blk_1")).IsSuccess);
        Assert.True(new BindAgentValidator().Validate(new BindAgentRequest("AW-4916", RexBlock: "-S")).IsError);
    }

    // why: an agent Sindri starts has no REX_BLOCK, so its --rex-block "$REX_BLOCK" sends an empty string
    [Fact, Trait("Lane", "unit")]
    public async Task An_empty_rex_block_is_not_given()
    {
        var request = new BindAgentRequest(Issue: "AW-4916", RexBlock: "");
        _ = await _h.Slice.HoldLease();
        using var entered = _h.Slice.Callers.Enter(A.Caller().Launched(Launch).Build());

        var result = await Service().Handle(request, Token);

        Assert.True(new BindAgentValidator().Validate(request).IsSuccess);
        Assert.Null(request.RexBlock);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_launched_session_binds_the_session_of_its_own_launch_and_the_event_carries_its_actor()
    {
        _ = await _h.Slice.HoldLease();
        using var entered = _h.Slice.Callers.Enter(A.Caller().Launched(Launch).Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", Pr: "jthorare/agentic-workflow#4916"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("sess-launched", "AW-4916"), (result.Value.Session, result.Value.Issue));
        var recorded = Assert.Single(_h.Slice.Store.Events);
        Assert.Equal(EventTypes.SessionLinked, recorded.Envelope.Type);
        Assert.Equal("session:launch:" + Launch, recorded.Envelope.Actor);
        Assert.Equal(new SessionLinked(_launched, ProjectId: null, "AW-4916", "jthorare/agentic-workflow#4916", Card: null), _h.Slice.Events.Payload<SessionLinked>(recorded).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_field_left_out_keeps_the_link_the_session_already_had()
    {
        _ = await _h.Slice.HoldLease();
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(_launched, ProjectId: null, "AW-1", PrimaryPr: null, Card: null));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Launched(Launch).Build());

        var result = await Service().Handle(new BindAgentRequest(Pr: "o/n#7"), Token);

        Assert.Equal(("AW-1", "o/n#7"), (result.Value.Issue, result.Value.Pr));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hand_started_session_is_the_one_live_state_file_with_its_rex_block()
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(Live("sess-rex", "blk_1")).With(Live("other", "blk_2")).With(Live("gone", "blk_1", HookState.Ended));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(_rexSession.Value, result.Value.Session);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("blk_9")]
    [InlineData(null)]
    public async Task Without_a_session_of_its_own_nothing_is_bound_and_nothing_is_recorded(string? block)
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(Live("sess-rex", "blk_1"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: block), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_live_sessions_with_one_rex_block_are_nobody_alone()
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(Live("a", "blk_1")).With(Live("b", "blk_1")).With(Dead("c", "blk_1"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Of_two_files_one_process_wrote_the_newest_is_the_session_that_binds(bool newestFirst)
    {
        // why: '/new' in Codex starts a new session in the same process, and Codex has no SessionEnd, so the replaced session's file stays idle beside the new one's.
        _ = await _h.Slice.HoldLease();
        var newest = Live("sess-rex", "blk_1") with { At = DateTimeOffset.UnixEpoch.AddMinutes(5) };
        var replaced = newest with { Session = SessionId.From("replaced"), At = DateTimeOffset.UnixEpoch };
        _ = newestFirst ? _fleet.With(newest).With(replaced) : _fleet.With(replaced).With(newest);
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(_rexSession.Value, result.Value.Session);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dead_sessions_idle_file_in_the_same_block_does_not_stand_in_the_way_of_the_live_one()
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(Dead("s1", "blk_1")).With(Live("sess-rex", "blk_1"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(_rexSession.Value, result.Value.Session);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_block_whose_only_file_is_a_dead_sessions_has_no_live_session_and_binds_nothing()
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(Dead("s1", "blk_1"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Contains("no live session", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_recycled_pid_is_not_the_sessions_agent()
    {
        _ = await _h.Slice.HoldLease();
        _ = _processes.With(new ProcessEntry(3000, ParentPid: 1, "bash", Tty: 0, StartTicks: 99_999));
        _ = _fleet.With(Dead("s1", "blk_1"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_file_that_records_no_agent_process_is_not_live_and_the_refusal_says_so()
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(State("s1", "blk_1"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Contains("records no agent process", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unreadable_process_table_is_its_own_error_and_binds_nothing()
    {
        _ = await _h.Slice.HoldLease();
        _ = _fleet.With(Live("sess-rex", "blk_1"));
        _processes.Fail();
        using var entered = _h.Slice.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "AW-4916", RexBlock: "blk_1"), Token);

        Assert.Equal(SindriErrors.SessionsUnavailable.Code, result.Error.Code);
        Assert.Empty(_h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_request_has_no_member_that_names_a_session() =>
        Assert.DoesNotContain(typeof(BindAgentRequest).GetProperties(), static p => p.Name.Contains("Session", StringComparison.OrdinalIgnoreCase));

    private sealed class Launches(SessionId session) : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken)
        {
            var row = new LaunchRow(launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "engine", LaunchState.Started, DateTimeOffset.UnixEpoch, OutcomeAt: null,
                Code: null, Message: null, Stage: null, SessionId: session, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null,
                new LaunchStep(), Sequence: 1);
            return ValueTask.FromResult(Results.Success<LaunchRow?>(row));
        }

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
