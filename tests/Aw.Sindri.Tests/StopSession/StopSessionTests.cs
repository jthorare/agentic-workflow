using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.StopSession;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.StopSession;

/// <summary>POST /sindri/sessions/{provider}/{id}/stop (#3023): the owner only, and only the process the person saw, checked again right before SIGTERM.</summary>
public sealed class StopSessionTests
{
    private static readonly SessionRef _claude = new(AgentId.From("claude-code"), SessionId.From(SessionsRig.ClaudeId));

    private readonly SessionsRig _r = new();
    private readonly FakeProcessTable _table = new();
    private readonly FakeClaudeSessionRecords _records = new();
    private readonly FakeFleetStates _hooks = new();
    private readonly ThrowingSessionSignaller _noSignal = new();

    private StopSessionService Service(ISessionSignaller? signaller = null) =>
        new(_r.Snapshot, _table, _records, _hooks, signaller ?? _noSignal, _r.Base.Callers, _r.Base.Held, _r.Base.Store, _r.Base.Events);

    private static StopSessionRequest Seen(int pidOff = 0, long ticksOff = 0)
    {
        var claude = SessionsRig.Claude();
        return new StopSessionRequest(_claude, claude.Pid + pidOff, claude.StartTicks + ticksOff);
    }

    private async Task<ObservedSession> Live(long? processTicks = null, IReadOnlyList<SessionProblem>? problems = null)
    {
        _ = await _r.Base.HoldLease();
        var claude = SessionsRig.Claude();
        _ = _table.With(SessionData.Proc(claude.Pid, parent: 1, "claude", ticks: processTicks ?? claude.StartTicks));
        _ = _r.Publish([claude], problems: problems);
        return claude;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_signals_the_seen_process_once_and_records_it()
    {
        var claude = await Live();
        var signaller = new RecordingSignaller();
        using var human = _r.Human();

        var result = await Service(signaller).Handle(Seen(), SessionsRig.Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal([claude.Pid], signaller.Pids);
        var recorded = Assert.Single(_r.Base.Store.Events);
        Assert.Equal(new AgentOpRecorded(AgentRowId.From("session:" + _claude), "stop", string.Empty, string.Create(CultureInfo.InvariantCulture, $"pid:{claude.Pid}")), _r.Base.Events.Payload<AgentOpRecorded>(recorded).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_refuses_an_agent_session_and_a_paired_device()
    {
        _ = await Live();

        using (_r.SessionOf("api"))
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await Service().Handle(Seen(), SessionsRig.Token)).Error.Code);
        }

        using (_r.PairedDevice())
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await Service().Handle(Seen(), SessionsRig.Token)).Error.Code);
        }

        Assert.Empty(_r.Base.Store.Events);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(1, 0L)]
    [InlineData(0, 1L)]
    public async Task StopSession_refuses_when_the_person_saw_another_process(int pidOff, long ticksOff)
    {
        _ = await Live();
        using var human = _r.Human();

        var result = await Service().Handle(Seen(pidOff, ticksOff), SessionsRig.Token);

        Assert.Equal(SindriErrors.SessionConflict.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_signals_nothing_under_a_test_override()
    {
        _ = await Live(problems: [new SessionProblem("collector", SindriErrors.SessionsTestOverride.Code, "test override")]);
        using var human = _r.Human();

        var result = await Service().Handle(Seen(), SessionsRig.Token);

        Assert.Equal(SindriErrors.SessionsTestOverride.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_refuses_a_pid_that_was_reused_since_the_last_scan()
    {
        _ = await Live(processTicks: SessionsRig.Claude().StartTicks + 999);
        using var human = _r.Human();

        var result = await Service().Handle(Seen(), SessionsRig.Token);

        Assert.Equal(SindriErrors.SessionConflict.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_refuses_a_process_that_holds_another_session_since_the_last_scan()
    {
        var claude = await Live();
        _ = _records.With(new ClaudeRecord(claude.Pid, claude.StartTicks.ToString(CultureInfo.InvariantCulture)) { Session = SessionId.From(SessionsRig.CodexId) });
        using var human = _r.Human();

        var result = await Service().Handle(Seen(), SessionsRig.Token);

        Assert.Equal(SindriErrors.SessionConflict.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_returns_SND_SESSION_404_when_the_process_or_the_session_is_gone()
    {
        _ = await _r.Base.HoldLease();
        _ = _r.Publish([SessionsRig.Claude()]);
        using var human = _r.Human();

        var goneProcess = await Service().Handle(Seen(), SessionsRig.Token);
        _ = _r.Publish([]);
        var goneSession = await Service().Handle(Seen(), SessionsRig.Token);

        Assert.Equal((SindriErrors.SessionNotFound.Code, SindriErrors.SessionNotFound.Code), (goneProcess.Error.Code, goneSession.Error.Code));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopSession_sends_no_signal_when_the_lease_is_not_held()
    {
        var claude = SessionsRig.Claude();
        _ = _r.Publish([claude]);
        using var human = _r.Human();

        var result = await Service().Handle(Seen(), SessionsRig.Token);

        Assert.Equal(SindriErrors.NotRunning.Code, result.Error.Code);
    }

    private sealed class RecordingSignaller : ISessionSignaller
    {
        public List<int> Pids { get; } = [];

        public bool Terminate(int pid)
        {
            Pids.Add(pid);
            return true;
        }
    }
}
