using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Protocol;

public sealed class CursorCodecTests
{
    private readonly List<FailOpenRecord> _failOpens = [];

    private CursorCodec CreateCodec(string? transcriptDir = null)
    {
        var json = new HookJsonEngine();
        var settings = new HooksSettings(name => name == "AW_STATE_DIR" ? transcriptDir : null);
        return new CursorCodec(json, new RecordingFailOpen(_failOpens), new HookFilesystem(settings, json, new FakeTimeProvider()), new HookEnvironment(settings));
    }

    [Fact, Trait("Lane", "unit")]
    public void Decodes_beforeShellExecution_and_encodes_allow_and_deny_json()
    {
        var codec = CreateCodec();
        var raw = """{"hook_event_name":"beforeShellExecution","conversation_id":"cu-1","generation_id":"g-1","command":"rm -rf /","workspace_roots":["/tmp"]}""";
        var env = codec.Decode(raw, new HookExecutionOptions { Provider = ProviderKind.Cursor });

        Assert.Equal(HookEventKind.PreToolUse, env.Event);
        Assert.Equal("Bash", env.ToolName);
        Assert.Equal("rm -rf /", env.Command);
        Assert.Equal("cu-1", env.SessionId?.Value);
        Assert.Equal("/tmp", env.WorkingDirectory);

        using (var doc = JsonDocument.Parse(env.CanonicalJson))
        {
            var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).Take(2).ToArray();
            Assert.Equal(["session_id", "hook_event_name"], keys);
        }

        var denied = codec.Encode(env, HookDecision.Deny("BLOCKED: rm -rf"), "block-destructive.sh");
        Assert.Equal(0, denied.ExitCode);
        using (var doc = JsonDocument.Parse(denied.Stdout))
        {
            Assert.Equal("deny", doc.RootElement.GetProperty("permission").GetString());
            Assert.Equal("BLOCKED: rm -rf", doc.RootElement.GetProperty("agent_message").GetString());
            Assert.Equal("BLOCKED: rm -rf", doc.RootElement.GetProperty("user_message").GetString());
        }

        var allowed = codec.Encode(env, HookDecision.NeutralAllow(), "block-destructive.sh");
        Assert.Equal(0, allowed.ExitCode);
        Assert.Equal("""{"permission":"allow"}""", allowed.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public void Decodes_beforeMCPExecution_and_merges_preToolUse_updated_input()
    {
        var codec = CreateCodec();
        var mcpRaw = """{"hook_event_name":"beforeMCPExecution","conversation_id":"cu-auto","mcp_server_name":"linear.app","tool_name":"save_issue","tool_input":"{\"title\":\"x\"}"}""";
        var mcpEnv = codec.Decode(mcpRaw, new HookExecutionOptions { Provider = ProviderKind.Cursor });
        Assert.Equal("mcp__linear_app__save_issue", mcpEnv.ToolName);
        using (var doc = JsonDocument.Parse(mcpEnv.CanonicalJson))
        {
            Assert.Equal("x", doc.RootElement.GetProperty("tool_input").GetProperty("title").GetString());
        }

        var ptuRaw = """{"hook_event_name":"preToolUse","conversation_id":"cu-1","tool_name":"Shell","tool_input":{"command":"git status","working_directory":"/tmp"}}""";
        var ptuEnv = codec.Decode(ptuRaw, new HookExecutionOptions { Provider = ProviderKind.Cursor });
        var outPtu = codec.Encode(ptuEnv, new HookDecision { Verdict = HookVerdict.Allow, UpdatedCommand = "rtk git status" }, "rtk-rewrite.sh");
        using (var doc = JsonDocument.Parse(outPtu.Stdout))
        {
            var upd = doc.RootElement.GetProperty("updated_input");
            Assert.Equal("rtk git status", upd.GetProperty("command").GetString());
            Assert.Equal("/tmp", upd.GetProperty("working_directory").GetString());
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Extracts_stop_transcript_text_only_and_skips_transcript_on_afterAgentResponse()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aw-cursor-test-{Path.GetRandomFileName()}");
        _ = Directory.CreateDirectory(tmp);
        try
        {
            var transcript = Path.Combine(tmp, "transcript.jsonl");
            File.WriteAllText(
                transcript,
                """{"role":"assistant","message":{"content":[{"type":"text","text":"Done.\nREPLY TO META: only text"},{"type":"thinking","thinking":"REPLY TO META: never this"}]}}""" + "\n");

            var codec = CreateCodec(tmp);
            var stopRaw = JsonSerializer.Serialize(new { hook_event_name = "stop", conversation_id = "c-9", loop_count = 0, transcript_path = transcript });
            var stopEnv = codec.Decode(stopRaw, new HookExecutionOptions { Provider = ProviderKind.Cursor });
            Assert.Equal("Done.\nREPLY TO META: only text", stopEnv.LastAssistantMessage);
            Assert.False(stopEnv.StopHookActive);
            Assert.Null(stopEnv.TranscriptPath);

            var aarRaw = JsonSerializer.Serialize(new { hook_event_name = "afterAgentResponse", conversation_id = "c-9", text = "no marker", transcript_path = transcript });
            var aarEnv = codec.Decode(aarRaw, new HookExecutionOptions { Provider = ProviderKind.Cursor });
            Assert.Equal(HookEventKind.AfterAgentResponse, aarEnv.Event);
            Assert.Equal("no marker", aarEnv.LastAssistantMessage);
            Assert.Equal("{}", codec.Encode(aarEnv, HookDecision.NeutralAllow(), "meta-lane-gate.sh").Stdout);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Stop_and_subagentStop_silent_exit_two_default_to_continue_message()
    {
        var codec = CreateCodec();
        foreach (var ev in new[] { "stop", "subagentStop" })
        {
            var raw = $"{{\"hook_event_name\":\"{ev}\",\"conversation_id\":\"cu-1\",\"loop_count\":0}}";
            var env = codec.Decode(raw, new HookExecutionOptions { Provider = ProviderKind.Cursor });
            var denied = codec.Encode(env, new HookDecision { Verdict = HookVerdict.Deny, ExitedTwo = true }, "silent-deny.sh");
            Assert.Equal(0, denied.ExitCode);
            Assert.Equal("""{"followup_message":"Continue working on the task."}""", denied.Stdout);
        }

        var slugOpts = new HookExecutionOptions { Provider = ProviderKind.Cursor, ExplicitEventName = "pre-tool-use" };
        var slugEnv = codec.Decode("""{"conversation_id":"cu-1","tool_name":"Shell","tool_input":{"command":"ls"}}""", slugOpts);
        Assert.Equal("preToolUse", slugEnv.RawEventName);
        Assert.Equal("""{"permission":"allow"}""", codec.Encode(slugEnv, HookDecision.NeutralAllow(), "h").Stdout);
    }

    private sealed class RecordingFailOpen(List<FailOpenRecord> records) : IFailOpenLogWriter
    {
        public void Write(FailOpenRecord record) => records.Add(record);
    }
}
