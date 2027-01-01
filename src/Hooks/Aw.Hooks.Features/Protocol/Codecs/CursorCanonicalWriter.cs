using System.Text;
using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Canonical Claude-protocol JSON writer for Cursor events.</summary>
internal static class CursorCanonicalWriter
{
    internal static CursorNormalizedState MapEvent(JsonElement root, CursorBaseContext ctx) => ctx.RawEvent switch
    {
        "beforeShellExecution" => Base(HookEventKind.PreToolUse, "PreToolUse", ctx) with { ToolName = "Bash", Command = CodecJson.GetString(root, "command") ?? string.Empty },
        "preToolUse" => Base(HookEventKind.PreToolUse, "PreToolUse", ctx) with { ToolName = MapTool(CodecJson.GetString(root, "tool_name")), Command = ExtractCommand(root) },
        "beforeMCPExecution" => Base(HookEventKind.BeforeMcpExecution, "PreToolUse", ctx) with { ToolName = BuildMcpToolName(root) },
        "afterMCPExecution" => Base(HookEventKind.PostToolUse, "PostToolUse", ctx) with { ToolName = BuildMcpToolName(root) },
        "postToolUseFailure" => Base(HookEventKind.PostToolUseFailure, "PostToolUseFailure", ctx) with
        {
            ToolName = MapTool(CodecJson.GetString(root, "tool_name")),
            ErrorMessage = CodecJson.GetStringOrScalar(root, "error_message") ?? CodecJson.GetStringOrScalar(root, "error") ?? string.Empty,
            IsInterrupt = CodecJson.GetBool(root, "is_interrupt"),
        },
        "postToolUse" => Base(HookEventKind.PostToolUse, "PostToolUse", ctx) with { ToolName = MapTool(CodecJson.GetString(root, "tool_name")) },
        "beforeSubmitPrompt" => Base(HookEventKind.UserPromptSubmit, "UserPromptSubmit", ctx),
        "sessionStart" => Base(HookEventKind.SessionStart, "SessionStart", ctx),
        "sessionEnd" => Base(HookEventKind.SessionEnd, "SessionEnd", ctx),
        "stop" => Base(HookEventKind.Stop, "Stop", ctx) with
        {
            CanonicalTranscriptPath = null,
            LastAssistantMessage = ctx.LastText,
            StopHookActive = CodecJson.GetInt(root, "loop_count") > 0,
        },
        "afterAgentResponse" => Base(HookEventKind.AfterAgentResponse, "AfterAgentResponse", ctx) with
        {
            CanonicalTranscriptPath = null,
            LastAssistantMessage = CodecJson.GetString(root, "text"),
        },
        "subagentStart" => Base(HookEventKind.SubagentStart, "SubagentStart", ctx) with { ToolName = "Agent" },
        "subagentStop" => Base(HookEventKind.SubagentStop, "SubagentStop", ctx) with
        {
            LastAssistantMessage = CodecJson.GetString(root, "summary"),
            StopHookActive = CodecJson.GetInt(root, "loop_count") > 0,
        },
        _ => Base(HookEventKindNames.TryParseAny(ctx.RawEvent, out var p) ? p : HookEventKind.PreToolUse, ctx.RawEvent, ctx) with
        {
            ToolName = CodecJson.GetString(root, "tool_name"),
        },
    };

    internal static string WriteCanonical(JsonElement root, CursorNormalizedState s, IHookJsonEngine json) =>
        CodecJson.WriteJson(writer =>
        {
            writer.WriteStartObject();
            CodecJson.WriteNullableString(writer, "session_id", s.SessionId);
            writer.WriteString("hook_event_name", s.CanonicalEventName);
            CodecJson.WriteNullableString(writer, "prompt_id", s.PromptId);
            CodecJson.WriteNullableString(writer, "transcript_path", s.CanonicalTranscriptPath);
            CodecJson.WriteNullableString(writer, "cwd", s.Cwd);
            var handled = WriteEventFields(writer, root, s, json);
            _ = handled.Add("session_id");
            _ = handled.Add("hook_event_name");
            _ = handled.Add("prompt_id");
            _ = handled.Add("transcript_path");
            _ = handled.Add("cwd");
            CodecJson.CopyOtherProperties(writer, root, handled);
            writer.WriteEndObject();
        });

    private static HashSet<string> WriteEventFields(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, IHookJsonEngine json)
    {
        var handled = new HashSet<string>(StringComparer.Ordinal);
        if (WriteToolEventFields(writer, root, s, json, handled))
        {
            return handled;
        }

        WriteLifecycleEventFields(writer, root, s, handled);
        return handled;
    }

    private static bool WriteToolEventFields(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, IHookJsonEngine json, HashSet<string> handled)
    {
        switch (s.RawEventName)
        {
            case "beforeShellExecution":
                WriteShellFields(writer, s, handled);
                return true;
            case "preToolUse":
                WritePreToolUse(writer, root, s, json, handled);
                return true;
            case "beforeMCPExecution":
            case "afterMCPExecution":
                WriteMcpFields(writer, root, s, json, handled);
                return true;
            case "postToolUseFailure":
                WritePostFailure(writer, root, s, json, handled);
                return true;
            case "postToolUse":
                WritePostTool(writer, root, s, json, handled);
                return true;
            default:
                return false;
        }
    }

    private static void WriteLifecycleEventFields(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, HashSet<string> handled)
    {
        switch (s.RawEventName)
        {
            case "stop":
            case "afterAgentResponse":
                WriteStopFields(writer, s, handled);
                break;
            case "subagentStart":
                WriteSubagentStart(writer, root, handled);
                break;
            case "subagentStop":
                WriteSubagentStop(writer, root, s, handled);
                break;
            default:
                break;
        }
    }

    private static void WriteShellFields(Utf8JsonWriter writer, CursorNormalizedState s, HashSet<string> handled)
    {
        writer.WriteString("tool_name", "Bash");
        writer.WritePropertyName("tool_input");
        writer.WriteStartObject();
        writer.WriteString("command", s.Command ?? string.Empty);
        writer.WriteEndObject();
        _ = handled.Add("tool_name");
        _ = handled.Add("tool_input");
    }

    private static void WritePreToolUse(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, IHookJsonEngine json, HashSet<string> handled)
    {
        if (s.ToolName is not null)
        {
            writer.WriteString("tool_name", s.ToolName);
            _ = handled.Add("tool_name");
        }

        if (string.Equals(s.ToolName, "Agent", StringComparison.Ordinal))
        {
            WriteTaskInput(writer, root, json);
        }
        else
        {
            CodecJson.WriteJsonishProperty(writer, "tool_input", TryProp(root, "tool_input") ?? EmptyObject(), json);
        }

        _ = handled.Add("tool_input");
    }

    private static void WriteTaskInput(Utf8JsonWriter writer, JsonElement root, IHookJsonEngine json)
    {
        var raw = TryProp(root, "tool_input");
        JsonDocument? parsed = null;
        try
        {
            JsonElement ti;
            if (raw is { ValueKind: JsonValueKind.String } str && str.GetString() is { } text)
            {
                parsed = json.TryParseAny(text);
                ti = parsed?.RootElement ?? EmptyObject();
            }
            else
            {
                ti = raw is { ValueKind: JsonValueKind.Object } obj ? obj : EmptyObject();
            }

            writer.WritePropertyName("tool_input");
            writer.WriteStartObject();
            writer.WriteString("prompt", CodecJson.GetString(ti, "prompt") ?? CodecJson.GetString(ti, "task") ?? string.Empty);
            CodecJson.CopyOtherProperties(writer, ti, new HashSet<string>(StringComparer.Ordinal) { "prompt" });
            writer.WriteEndObject();
        }
        finally
        {
            parsed?.Dispose();
        }
    }

    private static void WriteMcpFields(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, IHookJsonEngine json, HashSet<string> handled)
    {
        writer.WriteString("tool_name", s.ToolName);
        CodecJson.WriteJsonishProperty(writer, "tool_input", TryProp(root, "tool_input") ?? EmptyObject(), json);
        CodecJson.WriteJsonishProperty(writer, "tool_response", TryProp(root, "result_json"), json);
        _ = handled.Add("tool_name");
        _ = handled.Add("tool_input");
        _ = handled.Add("tool_response");
    }

    private static void WritePostFailure(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, IHookJsonEngine json, HashSet<string> handled)
    {
        if (s.ToolName is not null)
        {
            writer.WriteString("tool_name", s.ToolName);
            _ = handled.Add("tool_name");
        }

        CodecJson.WriteJsonishProperty(writer, "tool_input", TryProp(root, "tool_input") ?? EmptyObject(), json);
        writer.WriteString("error", s.ErrorMessage ?? string.Empty);
        writer.WriteBoolean("is_interrupt", s.IsInterrupt);
        _ = handled.Add("tool_input");
        _ = handled.Add("error");
        _ = handled.Add("is_interrupt");
    }

    private static void WritePostTool(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, IHookJsonEngine json, HashSet<string> handled)
    {
        if (s.ToolName is not null)
        {
            writer.WriteString("tool_name", s.ToolName);
            _ = handled.Add("tool_name");
        }

        CodecJson.WriteJsonishProperty(writer, "tool_input", TryProp(root, "tool_input") ?? EmptyObject(), json);
        CodecJson.WriteJsonishProperty(writer, "tool_response", TryProp(root, "tool_output"), json);
        _ = handled.Add("tool_input");
        _ = handled.Add("tool_response");
    }

    private static void WriteStopFields(Utf8JsonWriter writer, CursorNormalizedState s, HashSet<string> handled)
    {
        if (string.Equals(s.RawEventName, "stop", StringComparison.Ordinal))
        {
            writer.WriteBoolean("stop_hook_active", s.StopHookActive);
            _ = handled.Add("stop_hook_active");
        }

        CodecJson.WriteNullableString(writer, "last_assistant_message", s.LastAssistantMessage);
        _ = handled.Add("last_assistant_message");
    }

    private static void WriteSubagentStart(Utf8JsonWriter writer, JsonElement root, HashSet<string> handled)
    {
        var subId = CodecJson.GetString(root, "subagent_id");
        var subType = CodecJson.GetString(root, "subagent_type") ?? string.Empty;
        var task = CodecJson.GetString(root, "task") ?? string.Empty;
        CodecJson.WriteNullableString(writer, "agent_id", subId);
        writer.WriteString("agent_type", subType);
        writer.WriteString("tool_name", "Agent");
        CodecJson.WriteNullableString(writer, "tool_use_id", CodecJson.GetString(root, "tool_call_id") ?? subId);
        writer.WritePropertyName("tool_input");
        writer.WriteStartObject();
        writer.WriteString("subagent_type", subType);
        writer.WriteString("prompt", task);
        writer.WriteString("description", task.Split('\n')[0]);
        writer.WriteEndObject();
        handled.UnionWith(["agent_id", "agent_type", "tool_name", "tool_use_id", "tool_input"]);
    }

    private static void WriteSubagentStop(Utf8JsonWriter writer, JsonElement root, CursorNormalizedState s, HashSet<string> handled)
    {
        CodecJson.WriteNullableString(writer, "agent_type", CodecJson.GetString(root, "subagent_type"));
        CodecJson.WriteNullableString(writer, "last_assistant_message", s.LastAssistantMessage);
        writer.WriteBoolean("stop_hook_active", s.StopHookActive);
        _ = handled.Add("agent_type");
        _ = handled.Add("last_assistant_message");
        _ = handled.Add("stop_hook_active");
    }

    private static CursorNormalizedState Base(HookEventKind kind, string canonical, CursorBaseContext ctx) =>
        new(kind, canonical, ctx.RawEvent, ctx.SessionId, ctx.PromptId, ctx.Cwd, ctx.Transcript,
            ToolName: null, Command: null, ErrorMessage: null, IsInterrupt: false, LastAssistantMessage: null, StopHookActive: false);

    private static string? MapTool(string? toolName) => toolName switch { "Shell" => "Bash", "Task" => "Agent", _ => toolName };

    private static string BuildMcpToolName(JsonElement root)
    {
        var server = CodecJson.GetString(root, "mcp_server_name") ?? "unknown";
        var sb = new StringBuilder(server.Length);
        foreach (var c in server)
        {
            sb.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        }

        return $"mcp__{sb}__{CodecJson.GetString(root, "tool_name") ?? string.Empty}";
    }

    private static string? ExtractCommand(JsonElement root) =>
        root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object ? CodecJson.GetString(ti, "command") : null;

    private static JsonElement? TryProp(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) ? prop : null;

    private static JsonElement EmptyObject()
    {
        using var doc = JsonDocument.Parse("{}");
        return doc.RootElement.Clone();
    }
}
