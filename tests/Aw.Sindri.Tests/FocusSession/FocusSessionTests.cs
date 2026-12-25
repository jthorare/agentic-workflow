using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.FocusSession;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.FocusSession;

/// <summary>POST /sindri/sessions/{provider}/{id}/focus (collector spec CA-4, CO-4a; #3023): owner-only focus with copy fallback, stale-start guard, and test-override safety.</summary>
public sealed class FocusSessionTests
{
    private static readonly SessionRef _claude = new(AgentId.From("claude-code"), SessionId.From(SessionsRig.ClaudeId));

    private readonly SessionsRig _r = new();
    private readonly StubFocuser _focuser = new();

    private FocusSessionService Service() => new(_r.Snapshot, _focuser, _r.Base.Callers, _r.Base.Held, _r.Base.Store, _r.Base.Events);

    [Fact, Trait("Lane", "unit")]
    public async Task FocusSession_focuses_a_live_session_for_the_owner_and_records_agent_op()
    {
        _ = await _r.Base.HoldLease();
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var result = await Service().Handle(new FocusSessionRequest(_claude, SessionsRig.Claude().StartedAt), SessionsRig.Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("focused", "warp", "Brought Warp forward"), (result.Value.Outcome, result.Value.Method, result.Value.Text));
        _ = Assert.Single(_focuser.Calls);
        var recorded = Assert.Single(_r.Base.Store.Events);
        Assert.Equal(EventTypes.AgentOp, recorded.Envelope.Type);
        Assert.Equal(new AgentOpRecorded(AgentRowId.From("session:" + _claude), "focus", string.Empty, "focused:warp"), _r.Base.Events.Payload<AgentOpRecorded>(recorded).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FocusSession_refuses_a_session_caller_with_SND_AUTH_002()
    {
        _ = await _r.Base.HoldLease();
        _ = _r.Publish(SessionsRig.Three);
        using var session = _r.SessionOf("api");

        var result = await Service().Handle(new FocusSessionRequest(_claude), SessionsRig.Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(_focuser.Calls);
        Assert.Empty(_r.Base.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FocusSession_returns_SND_SESSION_404_when_the_session_is_missing_or_ended()
    {
        _ = await _r.Base.HoldLease();
        _ = _r.Publish([], ended: [new EndedSession(SessionsRig.Claude(), SessionData.T0)]);
        using var human = _r.Human();

        var result = await Service().Handle(new FocusSessionRequest(_claude), SessionsRig.Token);

        Assert.Equal(SindriErrors.SessionNotFound.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FocusSession_returns_SND_SESSION_409_when_expectStartedAt_differs()
    {
        _ = await _r.Base.HoldLease();
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var result = await Service().Handle(new FocusSessionRequest(_claude, SessionData.T0.AddHours(-2)), SessionsRig.Token);

        Assert.Equal(SindriErrors.SessionConflict.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FocusSession_returns_copy_only_when_test_override_is_active()
    {
        _ = await _r.Base.HoldLease();
        _ = _r.Publish(SessionsRig.Three, problems: [new SessionProblem("collector", SindriErrors.SessionsTestOverride.Code, "test override")]);
        using var human = _r.Human();

        var result = await Service().Handle(new FocusSessionRequest(_claude), SessionsRig.Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("copy", "none"), (result.Value.Outcome, result.Value.Method));
        Assert.Equal(["tmux", "-S", "/tmp/tmux-1000/default", "attach", "-t", "=main"], result.Value.Copy);
        Assert.Empty(_focuser.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public void SessionFocusRules_builds_tmux_attach_command_and_validates_socket_and_warp_url()
    {
        var argv = SessionFocusRules.CopyArgv(SessionsRig.Claude());

        Assert.Equal(["tmux", "-S", "/tmp/tmux-1000/default", "attach", "-t", "=main"], argv);
        Assert.True(SessionFocusRules.IsSafeSocket("/tmp/tmux-1000/default"));
        Assert.False(SessionFocusRules.IsSafeSocket("../relative"));
        Assert.True(SessionFocusRules.IsSafeWarpUrl("warp://session/0123456789abcdef0123456789abcdef"));
        Assert.False(SessionFocusRules.IsSafeWarpUrl("warp://session/not-hex"));
    }

    private sealed class StubFocuser : ISessionFocuser
    {
        public List<SessionRef> Calls { get; } = [];

        public ValueTask<SessionFocusOutcome> Focus(ObservedSession session, CancellationToken cancellationToken)
        {
            Calls.Add(session.Ref);
            return ValueTask.FromResult(new SessionFocusOutcome("focused", "warp", "Brought Warp forward"));
        }
    }
}
