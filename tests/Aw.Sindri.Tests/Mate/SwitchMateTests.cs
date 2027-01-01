using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A person lets another agent go on as the Mate (POST /sindri/mate/switch, issue 5696).</summary>
public sealed class SwitchMateTests : IDisposable
{
    private readonly MateSwitchWorld _world = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _world.Dispose();

    [Fact, Trait("Lane", "unit")]
    public async Task Post_mate_switch_switches_agent_and_model()
    {
        await _world.Runs();
        _world.Transcript.Lines[MateSwitchWorld.ClaudeTalk] = [MateSwitchWorld.You(1, "what is open?"), MateSwitchWorld.Mate(2, "Two cards.")];

        var switched = await _world.Switch().Handle(new SwitchMateRequest("antigravity", "gemini-4-neon-low"), Token);

        Assert.Equal(("running", "Antigravity answers now, because you asked for it.", "antigravity", "gemini-4-neon-low"), (switched.Value.State, switched.Value.Note, switched.Value.Provider, switched.Value.Model));
        Assert.Equal(["--model", "gemini-4-neon-low", "--prompt-interactive", MateSession.HandoffTask], _world.LastArgv.TakeLast(4), StringComparer.Ordinal);
        Assert.Equal(("antigravity", "gemini-4-neon-low", true), (_world.Record.Agent?.Value, _world.Record.Model, _world.Record.Picked));
        Assert.Contains("Two cards.", _world.Handoff, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_switch_waits_for_the_running_answer()
    {
        await _world.Runs();
        _world.Says(SessionState.Running);

        var asked = await _world.Switch().Handle(new SwitchMateRequest("codex"), Token);
        _ = await _world.Keeper().Observe(Token);

        Assert.Equal(("Codex goes on as the Mate when the running answer ends.", "claude-code"), (asked.Value.Note, asked.Value.Provider));
        _ = Assert.Single(_world.Host.Started);
        Assert.True(_world.Starts.SwitchWaits);

        _world.Says(SessionState.Idle);
        _ = await _world.Keeper().Observe(Token);

        Assert.Equal("codex", _world.LastArgv[0]);
        Assert.Equal((null, true), (_world.Record.Next, _world.Record.Picked));
        Assert.False(_world.Starts.SwitchWaits);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_picked_agent_is_kept_for_a_new_conversation()
    {
        await _world.Runs();
        _ = await _world.Switch().Handle(new SwitchMateRequest("codex"), Token);

        _ = await _world.Restart().Handle(new RestartMateRequest(Fresh: true), Token);

        Assert.Equal("codex", _world.LastArgv[0]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_switch_with_nothing_named_takes_the_next_agent()
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);

        _ = await _world.Switch().Handle(new SwitchMateRequest(), Token);

        Assert.Equal("claude", _world.LastArgv[0]);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-code", "opus", "max", "--model opus --effort max")]
    [InlineData("antigravity", "gemini-4-neon-high", "low", "--model gemini-4-neon-low --prompt-interactive")]
    public async Task An_effort_reaches_the_agent_the_way_it_takes_it(string provider, string model, string effort, string expected)
    {
        await _world.Runs("codex", MateSwitchWorld.GeminiTalk);

        var switched = await _world.Switch().Handle(new SwitchMateRequest(provider, model, effort), Token);

        Assert.True(switched.IsSuccess);
        Assert.Contains(expected, string.Join(' ', _world.LastArgv), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("codex", null, null, "SND-WAKE-009")]
    [InlineData("claude-code", null, null, "SND-WAKE-010")]
    [InlineData("antigravity", null, "extreme", "SND-WAKE-015")]
    [InlineData("antigravity", "no-such-model", null, "SND-REQ-001")]
    [InlineData("cursor", null, null, "SND-REQ-001")]
    public async Task What_cannot_run_is_refused_and_the_mate_stays(string provider, string? model, string? effort, string code)
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);
        _ = _world.Checks.SignedOut.Add("codex");
        _world.Usage.Add(new MateSwitchTests.Spent("claude-code", _world.Clock.GetUtcNow().AddHours(1)));

        var refused = await _world.Switch().Handle(new SwitchMateRequest(provider, model, effort), Token);

        Assert.Equal(code, refused.Error.Code);
        _ = Assert.Single(_world.Host.Started);
        Assert.Equal(0, _world.Records.Saves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_switch_goes_back_to_the_old_conversation()
    {
        await _world.Runs();
        _ = _world.CannotStart.Add("codex");

        var failed = await _world.Switch().Handle(new SwitchMateRequest("codex"), Token);

        Assert.Equal("SND-MATE-002", failed.Error.Code);
        Assert.Contains("Claude Code goes on", failed.Error.Message, StringComparison.Ordinal);
        Assert.Contains(MateSwitchWorld.ClaudeTalk, _world.LastArgv, StringComparer.Ordinal);
        Assert.Equal((true, "claude-code"), (_world.Record.Wanted, _world.Record.Agent?.Value));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Only_the_owner_or_a_paired_device_switches_the_mate()
    {
        await _world.Runs();
        CallerContext[] others =
        [
            A.Caller().Session().Build(),
            A.Caller().Mate().Build(),
            CallerContext.Remote(device: null, new SequentialIdGenerator()),
        ];

        foreach (var caller in others)
        {
            var refused = await _world.Switch(caller).Handle(new SwitchMateRequest("codex"), Token);
            Assert.Equal("SND-AUTH-002", refused.Error.Code);
        }

        _ = Assert.Single(_world.Host.Started);

        var paired = CallerContext.Remote(DeviceId.From("dev_" + new string('0', 32)), new SequentialIdGenerator());
        var switched = await _world.Switch(paired).Handle(new SwitchMateRequest("codex"), Token);
        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.ToString() : null);
        Assert.Equal(("running", "codex"), (switched.Value.State, switched.Value.Provider));
        Assert.Null(switched.Value.ForwarderPort);
        Assert.Null(switched.Value.Socket);
        Assert.Null(switched.Value.Attach);
        Assert.Null(switched.Value.RexBlock);

        // Queued switch while Mate is actively running must also strip host-local paths for paired devices
        _world.Says(SessionState.Running, "codex");
        var queued = await _world.Switch(paired).Handle(new SwitchMateRequest("claude-code"), Token);
        Assert.True(queued.IsSuccess, queued.IsError ? queued.Error.ToString() : null);
        Assert.Equal(("running", "codex"), (queued.Value.State, queued.Value.Provider));
        Assert.Contains("Claude Code goes on as the Mate", queued.Value.Note, StringComparison.Ordinal);
        Assert.Null(queued.Value.ForwarderPort);
        Assert.Null(queued.Value.Socket);
        Assert.Null(queued.Value.Attach);
        Assert.Null(queued.Value.RexBlock);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Get_mate_and_standing_start_report_provider_model_and_note_for_paired_devices_while_stripping_host_paths()
    {
        var stopped = await _world.Get().Handle(new GetMateRequest(), Token);
        Assert.Equal(("stopped", null, null), (stopped.Value.State, stopped.Value.Provider, stopped.Value.Model));

        await _world.Runs();
        _world.Records.Record = _world.Record with { Model = "opus", Note = "Resumed last conversation." };
        var remoteCaller = CallerContext.Remote(DeviceId.From("dev_" + new string('0', 32)), new SequentialIdGenerator());

        var owner = await _world.Get().Handle(new GetMateRequest(), Token);
        var remote = await _world.Get(remoteCaller).Handle(new GetMateRequest(), Token);
        var standingOwner = await _world.Restart().Handle(new RestartMateRequest(OnlyIfStopped: true), Token);
        var standingRemote = await _world.Restart(remoteCaller).Handle(new RestartMateRequest(OnlyIfStopped: true), Token);

        Assert.Equal(("running", "claude-code", "opus", "Resumed last conversation."), (owner.Value.State, owner.Value.Provider, owner.Value.Model, owner.Value.Note));
        Assert.Equal(("running", "claude-code", "opus", "Resumed last conversation."), (remote.Value.State, remote.Value.Provider, remote.Value.Model, remote.Value.Note));
        Assert.Equal((null, null, null, null), (remote.Value.ForwarderPort, remote.Value.Socket, remote.Value.Attach, remote.Value.RexBlock));
        Assert.Equal(("running", "claude-code", "opus"), (standingOwner.Value.State, standingOwner.Value.Provider, standingOwner.Value.Model));
        Assert.Equal(("running", "claude-code", "opus"), (standingRemote.Value.State, standingRemote.Value.Provider, standingRemote.Value.Model));
        Assert.Equal((null, null, null, null), (standingRemote.Value.ForwarderPort, standingRemote.Value.Socket, standingRemote.Value.Attach, standingRemote.Value.RexBlock));
    }
}
