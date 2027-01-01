using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The Mate at its usage limit (issue 5696): the next agent goes on by itself and knows what was said, unless the profile says no or the Mate was stopped.</summary>
public sealed class MateSwitchTests : IDisposable
{
    private readonly MateSwitchWorld _world = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _world.Dispose();

    private async Task Look()
    {
        var looked = await _world.Keeper().Observe(Token);
        Assert.False(looked.IsError);
    }

    private void ClaudeIsOut(params MateLine[] said)
    {
        _ = _world.Limits.Out.Add("claude-code");
        _world.Transcript.Lines[MateSwitchWorld.ClaudeTalk] = said;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Selecting_the_agy_default_does_not_reuse_the_previous_model()
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);
        _world.Records.Record = _world.Record with { Model = "gemini-4-neon-high", Picked = true };

        var switched = await _world.Switch().Handle(new SwitchMateRequest("antigravity"), Token);

        Assert.Null(switched.Value.Model);
        Assert.DoesNotContain("--model", _world.LastArgv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_different_agent_in_the_mate_folder_cannot_take_over_the_running_agents_model()
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);
        _world.Records.Record = _world.Record with { Model = "gemini-4-neon-low", Picked = true };
        _world.Says(SessionState.Running, "codex");

        await Look();

        var status = await _world.Get().Handle(new GetMateRequest(), Token);
        Assert.Equal(("antigravity", "gemini-4-neon-low"), (status.Value.Provider, status.Value.Model));
        Assert.Equal(MateSwitchWorld.GeminiTalk, _world.Record.Conversation?.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_verified_rex_agent_corrects_a_stale_provider_without_inheriting_its_model()
    {
        var chat = new MateChatWorld();
        chat.Rex.Block = new MateRexBlock("session:mate", "block:mate");
        chat.Observe(MateChatWorld.InRex("block:mate", provider: "antigravity"));
        await _world.Runs("codex");
        _world.Records.Record = _world.Record with { Model = "gemini-4-neon-high" };

        var sight = new MateSight(chat.Snapshot, new Testing.FakeSindriHome("/home"), _world.Starts, chat.Seats());
        var (current, _) = await sight.Read(_world.Record, Token);

        Assert.Equal("antigravity", current.Agent?.Value);
        Assert.Null(current.Model);
        Assert.Equal(MateChatWorld.Session, current.Conversation?.Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restart_drops_an_automatic_or_delisted_antigravity_model(bool picked)
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);
        _world.Records.Record = _world.Record with { Model = picked ? "retired" : "gemini-4-neon-high", Picked = picked };

        var status = await _world.Restart().Handle(new RestartMateRequest(), Token);

        Assert.DoesNotContain("--model", _world.LastArgv, StringComparer.Ordinal);
        Assert.Equal("antigravity", status.Value.Provider);
        Assert.Null(status.Value.Model);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Restart_keeps_the_picked_antigravity_model_when_the_model_list_cannot_be_read()
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);
        _world.Records.Record = _world.Record with { Model = "gemini-4-neon-low", Picked = true };
        _ = _world.Models.With(AgentId.From("antigravity")); // a failed `agy models` reads as an empty list

        var status = await _world.Restart().Handle(new RestartMateRequest(), Token);

        Assert.Contains("gemini-4-neon-low", _world.LastArgv, StringComparer.Ordinal);
        Assert.Equal("gemini-4-neon-low", status.Value.Model);
        Assert.Equal(("gemini-4-neon-low", true), (_world.Record.Model, _world.Record.Picked));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_at_its_limit_continues_on_another_agent()
    {
        await _world.Runs();
        ClaudeIsOut(
            MateSwitchWorld.You(1, "move crd_0123456789abcdef to Done"),
            MateSwitchWorld.Mate(2, "Done. Shall I start the next one?"),
            MateSwitchWorld.You(3, "yes, start it"),
            MateSwitchWorld.Mate(4, "You've hit your session limit · resets 5pm (UTC)"));

        await Look();

        string[] expected = ["agy", "--dangerously-skip-permissions", "--prompt-interactive", MateSession.HandoffTask];
        Assert.Equal(expected, _world.LastArgv);
        Assert.Equal((true, "antigravity", null, false), (_world.Record.Wanted, _world.Record.Agent?.Value, _world.Record.Model, _world.Record.Picked));
        Assert.Equal("Antigravity answers now, because Claude Code is out of usage (resets 5pm (UTC)).", _world.Record.Note);
        Assert.Equal(SessionId.From(MateSwitchWorld.ClaudeTalk), _world.Record.Others?["claude-code"]);
        Assert.Contains("<untrusted source=\"sindri:mate\">", _world.Handoff, StringComparison.Ordinal);
        Assert.Contains("- crd_0123456789abcdef", _world.Handoff, StringComparison.Ordinal);
        Assert.Contains("Claude Code, 2026", _world.Handoff.Replace(KnownYear, "2026", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Answer it now, once.", _world.Handoff, StringComparison.Ordinal);
        Assert.DoesNotContain("hit your session limit", _world.Handoff, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_at_proxy_outage_400_continues_on_another_agent()
    {
        await _world.Runs();
        _world.Transcript.Lines[MateSwitchWorld.ClaudeTalk] =
        [
            MateSwitchWorld.You(1, "triage the open cards"),
            MateSwitchWorld.Mate(2, "API Error: 400 unknown provider for model claude-opus-4-6"),
        ];

        await Look();

        Assert.Equal("antigravity", _world.Record.Agent?.Value);
        Assert.Contains("Answer it now, once.", _world.Handoff, StringComparison.Ordinal);
        Assert.Contains("triage the open cards", _world.Handoff, StringComparison.Ordinal);
        Assert.DoesNotContain("unknown provider for model", _world.Handoff, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Assistant_prose_mentioning_proxy_400_does_not_switch()
    {
        await _world.Runs();
        _world.Transcript.Lines[MateSwitchWorld.ClaudeTalk] =
        [
            MateSwitchWorld.You(1, "why did the proxy fail?"),
            MateSwitchWorld.Mate(2, "It returned API Error: 400 unknown provider for model when accounts were disabled."),
        ];

        await Look();

        _ = Assert.Single(_world.Host.Started);
        Assert.Equal("claude-code", _world.Record.Agent?.Value);
    }

    private static string KnownYear => MateSwitchWorld.You(0, "x").At.Year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture);

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_with_the_switch_off_stops_at_its_limit()
    {
        _world.Profile(switchOnLimit: "off");
        await _world.Runs();
        ClaudeIsOut();
        _world.Usage.Add(new Spent("claude-code", _world.Clock.GetUtcNow().AddHours(2)));

        await Look();
        await Look();

        _ = Assert.Single(_world.Host.Started);
        Assert.Contains("Claude Code is out of usage until 2", _world.Record.Note, StringComparison.Ordinal);
        Assert.Contains("workflow.agent.switchOnLimit: off", _world.Record.Note, StringComparison.Ordinal);
        Assert.Equal(1, _world.Records.Saves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_waits_when_no_other_agent_can_go_on()
    {
        _world.Checks.SignedOut.UnionWith(["antigravity", "codex"]);
        await _world.Runs();
        ClaudeIsOut(MateSwitchWorld.You(1, "hello"), MateSwitchWorld.Mate(2, "You've hit your weekly limit · resets 5pm (UTC)"));

        await Look();

        _ = Assert.Single(_world.Host.Started);
        Assert.Equal("The Mate waits: Claude Code is out of usage (resets 5pm (UTC)). No other agent can go on now.", _world.Record.Note);

        _ = _world.Limits.Out.Remove("claude-code");
        await Look();

        Assert.Null(_world.Record.Note);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_that_is_out_everywhere_does_not_go_round()
    {
        await _world.Runs();
        _ = _world.Limits.Out.Add("claude-code");
        await Look();
        _ = _world.Limits.Out.Add("antigravity");
        await Look();
        _ = _world.Limits.Out.Add("codex");
        await Look();
        await Look();

        Assert.Equal(["claude-code", "agy", "codex"], _world.Host.Started.Select(static s => s.Argv[0]), StringComparer.Ordinal);
        Assert.StartsWith("The Mate waits: Codex is out of usage", _world.Record.Note, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Last_message_is_answered_once()
    {
        await _world.Runs();
        var typed = MateMessageId.From("01a2951f-49fe-7887-b000-c1ea7b801a23");
        _ = _world.Receipts.Save(MateReceipts.None.With(new MateReceipt(typed, MateReceipt.FingerprintOf(typed, "ship it"), MateSend.Delivered)));
        ClaudeIsOut(MateSwitchWorld.You(1, "ship it"));

        await Look();
        Assert.Equal(typed.Value, _world.Record.Resent);
        Assert.Contains("Answer it now, once.", _world.Handoff, StringComparison.Ordinal);

        _ = _world.Limits.Out.Add("antigravity");   // before it answered
        await Look();

        Assert.Equal("codex", _world.LastArgv[0]);
        Assert.Equal(typed.Value, _world.Record.Resent);
        Assert.DoesNotContain("Answer it now, once.", _world.Handoff, StringComparison.Ordinal);
        Assert.Contains("Another agent already got it once", _world.Handoff, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_answered_message_is_not_asked_again()
    {
        await _world.Runs();
        ClaudeIsOut(MateSwitchWorld.You(1, "what is open?"), MateSwitchWorld.Mate(2, "Two cards."));

        await Look();

        Assert.Null(_world.Record.Resent);
        Assert.DoesNotContain("## The message without an answer", _world.Handoff, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Switching_back_resumes_the_old_conversation_with_handoff()
    {
        await _world.Runs("antigravity", MateSwitchWorld.GeminiTalk);
        _world.Records.Record = _world.Record with { Others = new Dictionary<string, SessionId>(StringComparer.Ordinal) { ["claude-code"] = SessionId.From(MateSwitchWorld.ClaudeTalk) } };
        _world.Transcript.Lines[MateSwitchWorld.ClaudeTalk] = [MateSwitchWorld.You(1, "the old question"), MateSwitchWorld.Mate(2, "the old answer")];
        _world.Transcript.Lines[MateSwitchWorld.GeminiTalk] = [MateSwitchWorld.You(3, MateSession.HandoffTask), MateSwitchWorld.You(4, "the new question"), MateSwitchWorld.Mate(5, "the new answer")];
        _ = _world.Limits.Out.Add("antigravity");

        await Look();

        var argv = _world.LastArgv.ToList();
        Assert.Equal(MateSwitchWorld.ClaudeTalk, argv[argv.IndexOf("--resume") + 1]);
        Assert.Equal(["--model", "opus", MateSession.HandoffTask], argv.TakeLast(3), StringComparer.Ordinal);
        Assert.Equal((MateSwitchWorld.ClaudeTalk, MateSwitchWorld.GeminiTalk), (_world.Record.Conversation?.Value, _world.Record.Others?["antigravity"].Value));
        Assert.Contains("the new answer", _world.Handoff, StringComparison.Ordinal);
        Assert.DoesNotContain("the old", _world.Handoff, StringComparison.Ordinal);
        Assert.DoesNotContain(MateSession.HandoffTask, _world.Handoff, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Stopped_Mate_stays_stopped(bool isRecorded)
    {
        await _world.Runs();
        ClaudeIsOut(MateSwitchWorld.You(1, "hello"));
        _ = await _world.Host.Stop(new HostRef(Core.Launch.HostKind.Tmux, "snd-mate"), Token);
        _world.Records.Record = _world.Record with { Wanted = !isRecorded };

        await Look();
        await Look();

        _ = Assert.Single(_world.Host.Started);
        Assert.False(_world.Record.Wanted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_ended_agent_that_the_collector_still_lists_starts_nothing()
    {
        await _world.Runs();
        ClaudeIsOut();
        _world.Says(SessionState.Idle);
        _world.Host.End("snd-mate");

        await Look();

        _ = Assert.Single(_world.Host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_that_cannot_start_is_passed_over()
    {
        await _world.Runs();
        ClaudeIsOut(MateSwitchWorld.You(1, "hello"));
        _ = _world.CannotStart.Add("antigravity");

        await Look();

        Assert.Equal("codex", _world.LastArgv[0]);
        Assert.Contains("Answer it now, once.", _world.Handoff, StringComparison.Ordinal);
        Assert.True(_world.Record.Out?.ContainsKey("antigravity"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_goes_back_to_its_own_conversation_when_nobody_can_start()
    {
        await _world.Runs();
        ClaudeIsOut(MateSwitchWorld.You(1, "hello"));
        _world.CannotStart.UnionWith(["antigravity", "codex"]);

        await Look();

        Assert.Contains(MateSwitchWorld.ClaudeTalk, _world.LastArgv, StringComparer.Ordinal);
        Assert.Equal((true, "claude-code", null), (_world.Record.Wanted, _world.Record.Agent?.Value, _world.Record.Resent));
        Assert.Contains("Codex could not start", _world.Record.Note, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_starts_on_the_agy_default_and_falls_back_to_Claude_Opus()
    {
        _ = await _world.Restart().Handle(new RestartMateRequest(), Token);
        Assert.Equal(["agy", "--dangerously-skip-permissions"], _world.LastArgv);

        _ = _world.Checks.SignedOut.Add("antigravity");
        _ = await _world.Restart().Handle(new RestartMateRequest(Fresh: true), Token);

        Assert.Equal("claude", _world.LastArgv[0]);
        Assert.Equal(["--model", "opus"], _world.LastArgv.TakeLast(2), StringComparer.Ordinal);
        Assert.Null(_world.Record.Others);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_with_nobody_of_the_order_starts_the_profiles_agent()
    {
        _world.Profile(target: "codex");
        _world.Checks.Installed = false;

        _ = await _world.Restart().Handle(new RestartMateRequest(), Token);

        Assert.Equal("codex", _world.LastArgv[0]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_restart_stays_with_the_agent_whose_conversation_it_resumes()
    {
        await _world.Runs();

        _ = await _world.Restart().Handle(new RestartMateRequest(), Token);

        Assert.Equal(["--resume", MateSwitchWorld.ClaudeTalk], _world.LastArgv.SkipWhile(static a => a != "--resume").Take(2), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_pinned_model_of_an_agent_wins()
    {
        _world.Profile(pin: new Dictionary<string, string>(StringComparer.Ordinal) { ["antigravity"] = "gemini-4-neon-low" });

        _ = await _world.Restart().Handle(new RestartMateRequest(), Token);

        Assert.Equal("gemini-4-neon-low", _world.LastArgv[^1]);
    }

    internal sealed class Spent(string provider, DateTimeOffset until) : IUsageLimitReader
    {
        public ProviderUsageLimit Read() => new(provider, UsageLimitState.Ok, until, [new UsageWindow("5h", 100, until)]);
    }
}
