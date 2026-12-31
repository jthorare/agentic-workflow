using System.Text.Json;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Canonical Claude-protocol JSON writer for Antigravity events.</summary>
internal static class AntigravityCanonicalWriter
{
    internal static (string? OrigTool, string? NormTool, string? Command) ExtractToolInfo(JsonElement root)
    {
        if (!root.TryGetProperty("toolCall", out var tc) || tc.ValueKind != JsonValueKind.Object)
        {
            return (null, null, null);
        }

        var name = CodecJson.GetString(tc, "name");
        if (string.Equals(name, "run_command", StringComparison.Ordinal))
        {
            var cmd = tc.TryGetProperty("args", out var args) && args.ValueKind == JsonValueKind.Object
                ? CodecJson.GetString(args, "CommandLine") ?? string.Empty
                : string.Empty;
            return (name, "Bash", cmd);
        }

        return (name, name, null);
    }

    internal static string WriteCanonical(JsonElement root, AntigravityNormalized s) =>
        CodecJson.WriteJson(writer =>
        {
            writer.WriteStartObject();
            CodecJson.WriteNullableString(writer, "session_id", s.SessionId);
            writer.WriteString("hook_event_name", s.CanonicalEvent);
            CodecJson.WriteNullableString(writer, "cwd", s.Cwd);
            writer.WriteNull("transcript_path");
            var handled = new HashSet<string>(StringComparer.Ordinal) { "session_id", "hook_event_name", "cwd", "transcript_path" };
            WriteEventSpecific(writer, root, s, handled);
            CodecJson.CopyOtherProperties(writer, root, handled);
            writer.WriteEndObject();
        });

    private static void WriteEventSpecific(Utf8JsonWriter writer, JsonElement root, AntigravityNormalized s, HashSet<string> handled)
    {
        var isPreTool = string.Equals(s.RawEvent, "PreToolUse", StringComparison.Ordinal);
        var isPostTool = string.Equals(s.RawEvent, "PostToolUse", StringComparison.Ordinal);
        if (isPreTool || isPostTool)
        {
            WriteToolFields(writer, root, s, handled);
            if (isPostTool && !string.IsNullOrEmpty(s.ErrorText))
            {
                writer.WriteString("error", s.ErrorText);
                _ = handled.Add("error");
            }
        }
        else if (string.Equals(s.RawEvent, "PreInvocation", StringComparison.Ordinal))
        {
            writer.WriteString("prompt", s.Prompt ?? string.Empty);
            _ = handled.Add("prompt");
        }
        else if (string.Equals(s.RawEvent, "Stop", StringComparison.Ordinal))
        {
            writer.WriteBoolean("stop_hook_active", s.StopActive);
            _ = handled.Add("stop_hook_active");
        }
    }

    private static void WriteToolFields(Utf8JsonWriter writer, JsonElement root, AntigravityNormalized s, HashSet<string> handled)
    {
        writer.WriteString("tool_name", s.NormTool ?? string.Empty);
        writer.WritePropertyName("tool_input");
        if (string.Equals(s.OrigTool, "run_command", StringComparison.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("command", s.Command ?? string.Empty);
            writer.WriteEndObject();
        }
        else if (root.TryGetProperty("toolCall", out var tc)
            && tc.ValueKind == JsonValueKind.Object
            && tc.TryGetProperty("args", out var args)
            && args.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            args.WriteTo(writer);
        }
        else
        {
            writer.WriteStartObject();
            writer.WriteEndObject();
        }

        var callId = root.TryGetProperty("toolCall", out var tc2) && tc2.ValueKind == JsonValueKind.Object
            ? CodecJson.GetString(tc2, "id")
            : null;
        CodecJson.WriteNullableString(writer, "tool_use_id", callId);
        _ = handled.Add("tool_name");
        _ = handled.Add("tool_input");
        _ = handled.Add("tool_use_id");
    }
}
