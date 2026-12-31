using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Infrastructure;

namespace Aw.Hooks.Tests.Protocol;

public sealed class ClaudeCodecTests
{
    private readonly List<FailOpenRecord> _failOpens = [];
    private readonly ClaudeCodec _codec;

    public ClaudeCodecTests()
    {
        _codec = new ClaudeCodec(new HookJsonEngine(), new RecordingFailOpen(_failOpens));
    }

    [Fact, Trait("Lane", "unit")]
    public void Neutral_allow_and_fail_open_emit_empty_stdout_and_exit_zero()
    {
        var opts = new HookExecutionOptions { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse };
        var env = _codec.Decode("""{"hook_event_name":"PreToolUse","session_id":"s-1","tool_name":"Bash","tool_input":{"command":"ls"}}""", opts);

        var allow = _codec.Encode(env, HookDecision.NeutralAllow(), "block-destructive.sh");
        Assert.Equal(0, allow.ExitCode);
        Assert.Equal(string.Empty, allow.Stdout);
        Assert.Equal(string.Empty, allow.Stderr);

        var failOpen = _codec.Encode(env, HookDecision.FailOpen(FailOpenCauses.HandlerFault), "block-destructive.sh");
        Assert.Equal(0, failOpen.ExitCode);
        Assert.Equal(string.Empty, failOpen.Stdout);

        var bareAllowJson = new HookDecision
        {
            Verdict = HookVerdict.Allow,
            RawJsonOutput = """{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}""",
        };
        var stripped = _codec.Encode(env, bareAllowJson, "external-write-guard.sh");
        Assert.Equal(0, stripped.ExitCode);
        Assert.Equal(string.Empty, stripped.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public void Deny_exits_two_with_reason_on_stderr_and_empty_stdout()
    {
        var opts = new HookExecutionOptions { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse };
        var env = _codec.Decode("""{"hook_event_name":"PreToolUse","session_id":"s-1","tool_name":"Bash","tool_input":{"command":"rm -rf /"}}""", opts);

        var denied = _codec.Encode(env, HookDecision.Deny("BLOCKED: rm -rf"), "block-destructive.sh");
        Assert.Equal(2, denied.ExitCode);
        Assert.Equal(string.Empty, denied.Stdout);
        Assert.Equal("BLOCKED: rm -rf", denied.Stderr);
    }

    [Fact, Trait("Lane", "unit")]
    public void Additional_context_and_updated_input_emit_hook_specific_json()
    {
        var opts = new HookExecutionOptions { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse };
        var env = _codec.Decode("""{"hook_event_name":"PreToolUse","session_id":"s-1","tool_name":"Bash","tool_input":{"command":"git status"}}""", opts);

        var decision = new HookDecision
        {
            Verdict = HookVerdict.Allow,
            AdditionalContext = "Note: use rtk",
            UpdatedCommand = "rtk git status",
        };
        var output = _codec.Encode(env, decision, "rtk-rewrite.sh");
        Assert.Equal(0, output.ExitCode);
        using var doc = JsonDocument.Parse(output.Stdout);
        var h = doc.RootElement.GetProperty("hookSpecificOutput");
        Assert.Equal("PreToolUse", h.GetProperty("hookEventName").GetString());
        Assert.Equal("allow", h.GetProperty("permissionDecision").GetString());
        Assert.Equal("Note: use rtk", h.GetProperty("additionalContext").GetString());
        Assert.Equal("rtk git status", h.GetProperty("updatedInput").GetProperty("command").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public void Malformed_input_logs_failopen_and_decodes_safely()
    {
        var opts = new HookExecutionOptions { Provider = ProviderKind.Claude, Event = HookEventKind.Stop };
        var env = _codec.Decode("not-json", opts);
        Assert.True(env.InputFailOpenLogged);
        var entry = Assert.Single(_failOpens);
        Assert.Equal("claude-adapter", entry.Hook);
        Assert.Equal(FailOpenCauses.InputUnparsable, entry.Cause);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FailOpenPolicy_isolates_throwing_handler_and_preserves_sticky_deny()
    {
        var policy = new FailOpenPolicy(new RecordingFailOpen(_failOpens));
        var opts = new HookExecutionOptions { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse };
        var env = _codec.Decode("""{"hook_event_name":"PreToolUse","session_id":"s-1","tool_name":"Bash","tool_input":{"command":"rm -rf /"}}""", opts);

        IHookHandler[] handlers =
        [
            new StubHandler("advisory-boom", HookStage.SideEffect, static (_, _) => throw new InvalidOperationException("boom")),
            new StubHandler("block-destructive", HookStage.Safety, static (_, _) => Task.FromResult(HookDecision.Deny("BLOCKED"))),
            new StubHandler("rtk-rewrite", HookStage.Rewrite, static (_, _) => Task.FromResult(new HookDecision { Verdict = HookVerdict.Allow, UpdatedCommand = "rtk rm -rf /" })),
        ];

        var decision = await policy.ExecutePipelineAsync(handlers, env, opts, CancellationToken.None);
        Assert.Equal(HookVerdict.Deny, decision.Verdict);
        Assert.Equal("BLOCKED", decision.Reason);
        Assert.Null(decision.UpdatedCommand);
        Assert.Contains(_failOpens, f => f.Hook == "advisory-boom" && f.Cause == FailOpenCauses.HandlerFault);
    }

    private sealed class RecordingFailOpen(List<FailOpenRecord> records) : IFailOpenLogWriter
    {
        public void Write(FailOpenRecord record) => records.Add(record);
    }

    private sealed class StubHandler(string name, HookStage stage, Func<HookEnvelope, HookExecutionOptions, Task<HookDecision>> run) : IHookHandler
    {
        public string Name => name;
        public HookStage Stage => stage;
        public bool Handles(HookEnvelope envelope) => true;
        public Task<HookDecision> ExecuteAsync(HookEnvelope envelope, HookExecutionOptions options, CancellationToken cancellationToken) => run(envelope, options);
    }
}
