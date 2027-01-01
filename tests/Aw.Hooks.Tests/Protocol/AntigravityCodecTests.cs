using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Infrastructure;

namespace Aw.Hooks.Tests.Protocol;

public sealed class AntigravityCodecTests
{
    private readonly List<FailOpenRecord> _failOpens = [];
    private readonly AntigravityCodec _codec;

    public AntigravityCodecTests()
    {
        _codec = new AntigravityCodec(new HookJsonEngine(), new RecordingFailOpen(_failOpens));
    }

    [Fact, Trait("Lane", "unit")]
    public void Decodes_camelCase_PreToolUse_and_always_emits_explicit_decision()
    {
        var raw = """{"conversationId":"c-1","cwd":"/repo","workspacePaths":["/repo"],"hookEventName":"PreToolUse","toolCall":{"id":"call_1","name":"run_command","args":{"CommandLine":"git status"}}}""";
        var env = _codec.Decode(raw, new HookExecutionOptions { Provider = ProviderKind.Antigravity });

        Assert.Equal("Bash", env.ToolName);
        Assert.Equal("git status", env.Command);
        Assert.Equal("c-1", env.SessionId?.Value);
        Assert.Null(env.TranscriptPath);

        using (var doc = JsonDocument.Parse(env.CanonicalJson))
        {
            var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).Take(2).ToArray();
            Assert.Equal(["session_id", "hook_event_name"], keys);
        }

        var allow = _codec.Encode(env, HookDecision.NeutralAllow(), "block-destructive.sh");
        Assert.Equal(0, allow.ExitCode);
        Assert.Equal("""{"decision":"allow"}""", allow.Stdout);

        var rewrite = _codec.Encode(env, new HookDecision { Verdict = HookVerdict.Allow, UpdatedCommand = "rtk git status" }, "rtk-rewrite.sh");
        using (var doc = JsonDocument.Parse(rewrite.Stdout))
        {
            Assert.Equal("allow", doc.RootElement.GetProperty("decision").GetString());
            Assert.Equal("rtk git status", doc.RootElement.GetProperty("overwrite").GetProperty("CommandLine").GetString());
        }

        var failOpen = _codec.EncodeFailOpen(HookEventKind.PreToolUse, "PreToolUse");
        Assert.Equal(0, failOpen.ExitCode);
        Assert.Equal("""{"decision":"allow"}""", failOpen.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public void PreInvocation_runs_on_zero_and_short_circuits_above_zero()
    {
        var first = """{"conversationId":"c-1","cwd":"/repo","hookEventName":"PreInvocation","invocationNum":0,"lastUserInput":"fix the test"}""";
        var env0 = _codec.Decode(first, new HookExecutionOptions { Provider = ProviderKind.Antigravity });
        Assert.False(env0.ShortCircuit);
        Assert.Equal("fix the test", env0.Prompt);
        using (var doc = JsonDocument.Parse(env0.CanonicalJson))
        {
            Assert.Equal("UserPromptSubmit", doc.RootElement.GetProperty("hook_event_name").GetString());
        }

        var injected = _codec.Encode(env0, new HookDecision { Verdict = HookVerdict.Allow, PlainTextOutput = "Branch: main" }, "git-context.sh");
        using (var doc = JsonDocument.Parse(injected.Stdout))
        {
            var text = doc.RootElement.GetProperty("injectSteps")[0].GetProperty("systemMessage").GetProperty("systemMessage").GetString();
            Assert.Equal("Branch: main", text);
        }

        var later = """{"conversationId":"c-1","cwd":"/repo","hookEventName":"PreInvocation","invocationNum":3,"lastUserInput":"fix the test"}""";
        var env3 = _codec.Decode(later, new HookExecutionOptions { Provider = ProviderKind.Antigravity });
        Assert.True(env3.ShortCircuit);
        var out3 = _codec.Encode(env3, HookDecision.NeutralAllow(), "turn-origin.sh");
        Assert.Equal(0, out3.ExitCode);
        Assert.Equal("{}", out3.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public void Null_toolCall_args_defaults_to_empty_object_and_cli_event_slug_translates_to_wire_name()
    {
        var raw = """{"conversationId":"c-1","cwd":"/tmp","hookEventName":"PreToolUse","toolCall":{"id":"1","name":"view_file","args":null}}""";
        var env = _codec.Decode(raw, new HookExecutionOptions { Provider = ProviderKind.Antigravity, ExplicitEventName = "pre-tool-use" });

        Assert.Equal("PreToolUse", env.RawEventName);
        using (var doc = JsonDocument.Parse(env.CanonicalJson))
        {
            Assert.Equal("PreToolUse", doc.RootElement.GetProperty("hook_event_name").GetString());
            Assert.Equal(JsonValueKind.Object, doc.RootElement.GetProperty("tool_input").ValueKind);
            Assert.Empty(doc.RootElement.GetProperty("tool_input").EnumerateObject());
        }

        Assert.Equal("""{"decision":"allow"}""", _codec.Encode(env, HookDecision.NeutralAllow(), "h").Stdout);
        Assert.Equal("""{"decision":"allow"}""", _codec.EncodeFailOpen(HookEventKind.PreToolUse, "pre-tool-use").Stdout);
    }

    private sealed class RecordingFailOpen(List<FailOpenRecord> records) : IFailOpenLogWriter
    {
        public void Write(FailOpenRecord record) => records.Add(record);
    }
}
