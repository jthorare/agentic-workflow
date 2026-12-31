using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Infrastructure;

namespace Aw.Hooks.Tests.Protocol;

public sealed class CodexCodecTests
{
    private readonly List<FailOpenRecord> _failOpens = [];
    private readonly CodexCodec _codec;

    public CodexCodecTests()
    {
        _codec = new CodexCodec(new HookJsonEngine(), new RecordingFailOpen(_failOpens));
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalizes_exec_command_argv_and_disables_rewrite()
    {
        var raw = """{"hook_event_name":"PreToolUse","session_id":"cx-1","turn_id":"t-1","tool_name":"exec_command","tool_input":{"cmd":["git","reset","--hard"]}}""";
        var env = _codec.Decode(raw, new HookExecutionOptions { Provider = ProviderKind.Codex });

        Assert.Equal("Bash", env.ToolName);
        Assert.Equal("git reset --hard", env.Command);
        Assert.False(env.RewriteAllowed);

        using var doc = JsonDocument.Parse(env.CanonicalJson);
        Assert.Equal("Bash", doc.RootElement.GetProperty("tool_name").GetString());
        Assert.Equal("git reset --hard", doc.RootElement.GetProperty("tool_input").GetProperty("command").GetString());
        Assert.Equal("t-1", doc.RootElement.GetProperty("prompt_id").GetString());
    }

    [Fact, Trait("Lane", "unit")]
    public void Extracts_aw_tool_failed_from_nonzero_exit_code_text_and_fields()
    {
        var textFailure = """{"hook_event_name":"PostToolUse","session_id":"cx-1","tool_name":"Bash","tool_input":{"command":"false"},"tool_response":"Process exited with code 2\nfatal: bad"}""";
        var env1 = _codec.Decode(textFailure, new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.True(env1.ToolFailed);
        Assert.Contains("Process exited with code 2", env1.ErrorMessage, StringComparison.Ordinal);
        using (var doc = JsonDocument.Parse(env1.CanonicalJson))
        {
            Assert.True(doc.RootElement.GetProperty("aw_tool_failed").GetBoolean());
        }

        var objFailure = """{"hook_event_name":"PostToolUse","session_id":"cx-1","tool_name":"exec_command","tool_input":{"cmd":"pytest"},"tool_response":{"exit_code":1,"output":"1 failed"}}""";
        var env2 = _codec.Decode(objFailure, new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.True(env2.ToolFailed);
        Assert.Equal("1 failed", env2.ErrorMessage);

        var ok = """{"hook_event_name":"PostToolUse","session_id":"cx-1","tool_name":"Bash","tool_input":{"command":"ls"},"tool_response":"Exit code: 0\nok"}""";
        var env3 = _codec.Decode(ok, new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.False(env3.ToolFailed);
    }

    [Fact, Trait("Lane", "unit")]
    public void Strips_bare_permissionDecision_allow_without_updatedInput_and_keeps_rewrite_for_bash_string()
    {
        var bashEnv = _codec.Decode(
            """{"hook_event_name":"PreToolUse","session_id":"cx-1","tool_name":"Bash","tool_input":{"command":"git status"}}""",
            new HookExecutionOptions { Provider = ProviderKind.Codex });
        var execEnv = _codec.Decode(
            """{"hook_event_name":"PreToolUse","session_id":"cx-1","tool_name":"exec_command","tool_input":{"cmd":"git status"}}""",
            new HookExecutionOptions { Provider = ProviderKind.Codex });

        var rtkDecision = new HookDecision
        {
            Verdict = HookVerdict.Allow,
            RawJsonOutput = """{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow","updatedInput":{"command":"rtk git status"}}}""",
        };

        var bashOut = _codec.Encode(bashEnv, rtkDecision, "rtk-rewrite.sh");
        Assert.Equal(0, bashOut.ExitCode);
        using (var doc = JsonDocument.Parse(bashOut.Stdout))
        {
            var h = doc.RootElement.GetProperty("hookSpecificOutput");
            Assert.Equal("allow", h.GetProperty("permissionDecision").GetString());
            Assert.Equal("rtk git status", h.GetProperty("updatedInput").GetProperty("command").GetString());
        }

        // For exec_command, updatedInput is dropped -> bare allow is also stripped -> empty stdout
        var execOut = _codec.Encode(execEnv, rtkDecision, "rtk-rewrite.sh");
        Assert.Equal(0, execOut.ExitCode);
        Assert.Equal(string.Empty, execOut.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public void Normalizes_spawn_agent_and_drops_stop_transcript_and_plain_text()
    {
        var spawn = """{"hook_event_name":"PreToolUse","session_id":"cx-1","turn_id":"t-9","tool_name":"spawn_agent","tool_input":{"message":"fix tests","agent_type":"worker","task_name":"fix_tests"}}""";
        var env = _codec.Decode(spawn, new HookExecutionOptions { Provider = ProviderKind.Codex });
        using (var doc = JsonDocument.Parse(env.CanonicalJson))
        {
            Assert.Equal("Agent", doc.RootElement.GetProperty("tool_name").GetString());
            var ti = doc.RootElement.GetProperty("tool_input");
            Assert.Equal("fix tests", ti.GetProperty("prompt").GetString());
            Assert.Equal("worker", ti.GetProperty("subagent_type").GetString());
            Assert.Equal("fix_tests", ti.GetProperty("name").GetString());
        }

        var stopEnv = _codec.Decode(
            """{"hook_event_name":"Stop","session_id":"cx-1","transcript_path":"/tmp/rollout.jsonl","last_assistant_message":"done"}""",
            new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.Null(stopEnv.TranscriptPath);
        var plainStop = _codec.Encode(stopEnv, new HookDecision { Verdict = HookVerdict.Allow, PlainTextOutput = "just text" }, "hook.sh");
        Assert.Equal(string.Empty, plainStop.Stdout);

        var denyStop = _codec.Encode(stopEnv, new HookDecision { Verdict = HookVerdict.Deny, ExitedTwo = true }, "hook.sh");
        Assert.Equal(2, denyStop.ExitCode);
        Assert.Equal("Continue working on the task.", denyStop.Stderr);
    }

    [Fact, Trait("Lane", "unit")]
    public void EncodeNonRaw_preserves_Ask_rewrite_and_AdditionalContext_even_with_PlainTextOutput()
    {
        var env = _codec.Decode(
            """{"hook_event_name":"PreToolUse","session_id":"cx-1","tool_name":"Bash","tool_input":{"command":"git status"}}""",
            new HookExecutionOptions { Provider = ProviderKind.Codex });

        var askOut = _codec.Encode(env, new HookDecision { Verdict = HookVerdict.Ask, Reason = "confirm?", PlainTextOutput = "note" }, "gate.sh");
        Assert.Equal(0, askOut.ExitCode);
        using (var doc = JsonDocument.Parse(askOut.Stdout))
        {
            var h = doc.RootElement.GetProperty("hookSpecificOutput");
            Assert.Equal("ask", h.GetProperty("permissionDecision").GetString());
            Assert.Equal("confirm?", h.GetProperty("permissionDecisionReason").GetString());
        }

        var ctxOut = _codec.Encode(env, new HookDecision { Verdict = HookVerdict.Allow, AdditionalContext = "ctx", PlainTextOutput = "note" }, "ctx.sh");
        using (var doc = JsonDocument.Parse(ctxOut.Stdout))
        {
            Assert.Equal("ctx", doc.RootElement.GetProperty("hookSpecificOutput").GetProperty("additionalContext").GetString());
        }

        var sessionEnv = _codec.Decode(
            """{"hook_event_name":"SessionStart","session_id":"cx-1"}""",
            new HookExecutionOptions { Provider = ProviderKind.Codex });
        var plainSession = _codec.Encode(sessionEnv, new HookDecision { Verdict = HookVerdict.Allow, PlainTextOutput = "Branch: main" }, "git-context.sh");
        Assert.Equal("Branch: main", plainSession.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public void ExtractShellCommand_falls_back_to_cmd_when_command_is_null_and_handles_null_tool_input()
    {
        var nullCommandPayload = """{"hook_event_name":"PreToolUse","session_id":"cx-1","tool_name":"exec_command","tool_input":{"command":null,"cmd":"rm -rf /"}}""";
        var env1 = _codec.Decode(nullCommandPayload, new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.Equal("Bash", env1.ToolName);
        Assert.Equal("rm -rf /", env1.Command);
        using (var doc = JsonDocument.Parse(env1.CanonicalJson))
        {
            Assert.Equal("rm -rf /", doc.RootElement.GetProperty("tool_input").GetProperty("command").GetString());
        }

        var nullInputPayload = """{"hook_event_name":"PreToolUse","session_id":"cx-1","tool_name":"Bash","tool_input":null}""";
        var env2 = _codec.Decode(nullInputPayload, new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.Equal(string.Empty, env2.Command);
        using (var doc = JsonDocument.Parse(env2.CanonicalJson))
        {
            Assert.Equal(string.Empty, doc.RootElement.GetProperty("tool_input").GetProperty("command").GetString());
        }

        var arrayInputPayload = """{"hook_event_name":"PreToolUse","session_id":"cx-1","tool_name":"exec_command","tool_input":["rm","-rf","/"]}""";
        var env3 = _codec.Decode(arrayInputPayload, new HookExecutionOptions { Provider = ProviderKind.Codex });
        Assert.Equal("rm -rf /", env3.Command);
        using (var doc = JsonDocument.Parse(env3.CanonicalJson))
        {
            Assert.Equal("rm -rf /", doc.RootElement.GetProperty("tool_input").GetProperty("command").GetString());
        }
    }

    private sealed class RecordingFailOpen(List<FailOpenRecord> records) : IFailOpenLogWriter
    {
        public void Write(FailOpenRecord record) => records.Add(record);
    }
}
