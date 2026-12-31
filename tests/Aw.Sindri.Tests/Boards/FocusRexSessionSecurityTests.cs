using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.FocusRexSession;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Open in Rex (boards spec D6, TP-10): the block id is strict before Rex sees it (no -S, -C, -e, no '..'), only the owner may ask, and every attempt that gets past the id check is audited with its code.</summary>
public sealed class FocusRexSessionSecurityTests
{
    private readonly SliceHarness _h = new();
    private readonly StubRex _rex = new();
    private readonly StubLocator _locator = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FocusRexSessionService Service() => new(_h.Callers, _rex, _h.Held, _h.Store, _h.Events, _locator);

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_a_paired_device_can_open_a_live_session_remotely(bool paired)
    {
        _ = await _h.HoldLease();
        _locator.Target = new TerminalTarget("sindri-launch", SocketIsPath: false, "snd-LCH-abc", "snd-LCH-abc", Foreign: false);
        var caller = CallerContext.Remote(paired ? DeviceId.From("dev_" + new string('1', 32)) : null, new SequentialIdGenerator());
        using var entered = _h.Callers.Enter(caller);

        var result = await Service().Handle(new FocusRexSessionRequest(Session: "snd-LCH-abc"), Token);

        if (paired)
        {
            Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
            Assert.Equal(["snd-LCH-abc@sindri-launch"], _rex.TmuxOpened);
        }
        else
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
            Assert.Empty(_rex.TmuxOpened);
        }

        var audit = Assert.Single(_h.Store.Events);
        Assert.Equal(caller.Actor, audit.Envelope.Actor);
        Assert.Equal(new RexFocusAttempted(paired ? "blk_tmux_snd-LCH-abc" : "snd-LCH-abc", paired ? "ok" : SindriErrors.AuthRefused.Code),
            _h.Events.Payload<RexFocusAttempted>(audit).Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("-S")]
    [InlineData("-C")]
    [InlineData("-e")]
    [InlineData("--session")]
    [InlineData("..")]
    [InlineData("a..b")]
    [InlineData("../x")]
    [InlineData("blk 1")]
    [InlineData("")]
    public void The_validator_refuses_a_flag_a_path_and_odd_text(string block)
    {
        var checkedRequest = new FocusRexSessionValidator().Validate(new FocusRexSessionRequest(block));

        Assert.True(checkedRequest.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, checkedRequest.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_validator_takes_a_well_formed_id_and_refuses_one_over_128() =>
        Assert.Equal([true, false], [new FocusRexSessionValidator().Validate(new FocusRexSessionRequest("blk_01.ab:c-d")).IsSuccess, new FocusRexSessionValidator().Validate(new FocusRexSessionRequest(new string('a', 129))).IsSuccess]);

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_focuses_a_block_and_the_attempt_is_audited_as_ok()
    {
        _ = await _h.HoldLease();
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new FocusRexSessionRequest("blk_1"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("blk_1", "sess-1"), (result.Value.Block, result.Value.Session));
        Assert.Equal(["blk_1"], _rex.Blocks);
        var audit = Assert.Single(_h.Store.Events);
        Assert.Equal(EventTypes.RexFocusAttempted, audit.Envelope.Type);
        Assert.StartsWith("human:", audit.Envelope.Actor, StringComparison.Ordinal);
        Assert.Equal(new RexFocusAttempted("blk_1", "ok"), _h.Events.Payload<RexFocusAttempted>(audit).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_rex_cannot_focus_the_answer_is_snd_board_005_and_the_code_is_audited()
    {
        _ = await _h.HoldLease();
        _rex.Fail = true;
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new FocusRexSessionRequest("blk_1"), Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Equal(new RexFocusAttempted("blk_1", "SND-BOARD-005"), _h.Events.Payload<RexFocusAttempted>(Assert.Single(_h.Store.Events)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_id_that_fails_the_check_never_reaches_rex_and_is_never_written_to_the_ledger()
    {
        _ = await _h.HoldLease();
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new FocusRexSessionRequest("-S"), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Empty(_rex.Blocks);
        Assert.Empty(_h.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_opens_a_live_tmux_session_in_rex_and_it_is_audited()
    {
        _ = await _h.HoldLease();
        _locator.Target = new TerminalTarget("sindri-launch", SocketIsPath: false, "snd-LCH-abc", "snd-LCH-abc", Foreign: false);
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new FocusRexSessionRequest(Session: "snd-LCH-abc"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("blk_tmux_snd-LCH-abc", "sess-tmux"), (result.Value.Block, result.Value.Session));
        Assert.Equal(["snd-LCH-abc@sindri-launch"], _rex.TmuxOpened);
        var audit = Assert.Single(_h.Store.Events);
        Assert.Equal(new RexFocusAttempted("blk_tmux_snd-LCH-abc", "ok"), _h.Events.Payload<RexFocusAttempted>(audit).Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("-S")]
    [InlineData("claude-code/../etc")]
    [InlineData("claude-code/a/b")]
    public async Task An_invalid_session_ref_never_reaches_rex_or_the_ledger(string bad)
    {
        _ = await _h.HoldLease();
        using var entered = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await Service().Handle(new FocusRexSessionRequest(Session: bad), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Empty(_rex.TmuxOpened);
        Assert.Empty(_h.Store.Events);
    }

    private sealed class StubLocator : ITerminalPaneLocator
    {
        public TerminalTarget? Target { get; set; }

        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<TerminalTarget>>(Target is { } t ? t : SindriErrors.AgentPaneGone.With("gone"));
    }

    private sealed class StubRex : IRexSessions
    {
        public List<string> Blocks { get; } = [];

        public List<string> TmuxOpened { get; } = [];

        public bool Fail { get; set; }

        public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken)
        {
            Blocks.Add(block);
            return ValueTask.FromResult<Result<string>>(Fail ? SindriErrors.RexUnavailable.With("no rex") : "sess-1");
        }

        public ValueTask<Result<RexOpenedBlock>> OpenTmux(string label, string socket, bool socketIsPath, string tmuxSession, CancellationToken cancellationToken)
        {
            TmuxOpened.Add($"{tmuxSession}@{socket}");
            return ValueTask.FromResult<Result<RexOpenedBlock>>(Fail
                ? SindriErrors.RexUnavailable.With("no rex")
                : new RexOpenedBlock("blk_tmux_" + tmuxSession, "sess-tmux"));
        }
    }
}
