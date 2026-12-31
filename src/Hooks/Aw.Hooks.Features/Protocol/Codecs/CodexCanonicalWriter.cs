using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Normalized fields and canonical JSON writer for Codex payloads.</summary>
internal static partial class CodexCanonicalWriter
{
    private const int ErrorCapLength = 8192;

    private static readonly HashSet<string> _shellTools = new(StringComparer.Ordinal)
    {
        "Bash", "exec_command", "shell", "local_shell", "unified_exec", "shell_command",
    };

    private static readonly HashSet<string> _agentTools = new(StringComparer.Ordinal)
    {
        "Agent", "spawn_agent",
    };

    internal static bool IsShellTool(string toolName) => _shellTools.Contains(toolName);

    internal static bool IsAgentTool(string toolName) => _agentTools.Contains(toolName);

    internal static bool IsRewriteAllowed(string origTool, JsonElement root)
    {
        if (string.Equals(origTool, "Bash", StringComparison.Ordinal))
        {
            return root.TryGetProperty("tool_input", out var input)
                && input.ValueKind == JsonValueKind.Object
                && input.TryGetProperty("command", out var cmd)
                && cmd.ValueKind == JsonValueKind.String;
        }

        return !_shellTools.Contains(origTool);
    }

    internal static string ExtractShellCommand(JsonElement root)
    {
        if (!root.TryGetProperty("tool_input", out var input)
            || input.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return string.Empty;
        }

        if (input.ValueKind != JsonValueKind.Object)
        {
            return input.ValueKind == JsonValueKind.Array ? JoinArray(input) : ScalarText(input);
        }

        var hasCommand = input.TryGetProperty("command", out var cmd)
            && cmd.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
        if (!hasCommand
            && (!input.TryGetProperty("cmd", out cmd) || cmd.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined))
        {
            return string.Empty;
        }

        return cmd.ValueKind == JsonValueKind.Array ? JoinArray(cmd) : ScalarText(cmd);
    }

    internal static (bool Failed, string? Error) ExtractPostToolFailure(string rawEvent, string? normTool, JsonElement root)
    {
        if (!string.Equals(rawEvent, "PostToolUse", StringComparison.Ordinal)
            || !string.Equals(normTool, "Bash", StringComparison.Ordinal))
        {
            return (false, null);
        }

        if (!root.TryGetProperty("tool_response", out var resp) || resp.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return (false, null);
        }

        var text = ExtractResponseText(resp);
        if (string.Equals(ExtractExitCode(text, resp), "0", StringComparison.Ordinal))
        {
            return (false, null);
        }

        return (true, text.Length > ErrorCapLength ? text[..ErrorCapLength] : text);
    }

    internal static string WriteCanonical(JsonElement root, CodexNormalized state) =>
        CodecJson.WriteJson(writer =>
        {
            var sid = CodecJson.GetString(root, "session_id");
            var promptId = CodecJson.GetString(root, "prompt_id") ?? CodecJson.GetString(root, "turn_id");
            writer.WriteStartObject();
            CodecJson.WriteNullableString(writer, "session_id", sid);
            writer.WriteString("hook_event_name", state.RawEvent);
            CodecJson.WriteNullableString(writer, "prompt_id", promptId);
            WriteToolSection(writer, root, state);
            if (state.DropTranscript)
            {
                writer.WriteNull("transcript_path");
            }

            if (state.ToolFailed)
            {
                writer.WriteBoolean("aw_tool_failed", value: true);
                writer.WriteString("error", state.ErrorText ?? string.Empty);
            }

            CodecJson.CopyOtherProperties(writer, root, BuildExcludedKeys(state));
            writer.WriteEndObject();
        });

    private static void WriteToolSection(Utf8JsonWriter writer, JsonElement root, CodexNormalized state)
    {
        if (!state.IsShell && !state.IsAgent)
        {
            return;
        }

        writer.WriteString("tool_name", state.NormTool);
        writer.WritePropertyName("tool_input");
        if (state.IsShell)
        {
            WriteShellInput(writer, root, state.Command ?? string.Empty);
        }
        else
        {
            WriteAgentInput(writer, root);
        }
    }

    private static void WriteShellInput(Utf8JsonWriter writer, JsonElement root, string command)
    {
        writer.WriteStartObject();
        writer.WriteString("command", command);
        if (root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object)
        {
            CodecJson.CopyOtherProperties(writer, ti, new HashSet<string>(StringComparer.Ordinal) { "command" });
        }

        writer.WriteEndObject();
    }

    private static void WriteAgentInput(Utf8JsonWriter writer, JsonElement root)
    {
        var hasObj = root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object;
        writer.WriteStartObject();
        writer.WriteString("prompt", FirstString(ti, hasObj, "prompt", "message") ?? string.Empty);
        writer.WriteString("subagent_type", FirstString(ti, hasObj, "subagent_type", "agent_type") ?? string.Empty);
        CodecJson.WriteNullableString(writer, "name", FirstString(ti, hasObj, "name", "task_name"));
        writer.WriteString("description", FirstString(ti, hasObj, "description", "task_name") ?? string.Empty);
        if (hasObj)
        {
            CodecJson.CopyOtherProperties(writer, ti, new HashSet<string>(StringComparer.Ordinal) { "prompt", "subagent_type", "name", "description" });
        }

        writer.WriteEndObject();
    }

    private static string? FirstString(JsonElement obj, bool hasObj, string first, string second) =>
        hasObj ? CodecJson.GetString(obj, first) ?? CodecJson.GetString(obj, second) : null;

    private static HashSet<string> BuildExcludedKeys(CodexNormalized state)
    {
        var excluded = new HashSet<string>(StringComparer.Ordinal) { "session_id", "hook_event_name", "prompt_id" };
        if (state.IsShell || state.IsAgent)
        {
            _ = excluded.Add("tool_name");
            _ = excluded.Add("tool_input");
        }

        if (state.DropTranscript)
        {
            _ = excluded.Add("transcript_path");
        }

        if (state.ToolFailed)
        {
            _ = excluded.Add("aw_tool_failed");
            _ = excluded.Add("error");
        }

        return excluded;
    }

    private static string ExtractResponseText(JsonElement resp) => resp.ValueKind switch
    {
        JsonValueKind.String => resp.GetString() ?? string.Empty,
        JsonValueKind.Object => CodecJson.GetStringOrScalar(resp, "output")
            ?? CodecJson.GetStringOrScalar(resp, "aggregated_output")
            ?? CodecJson.GetStringOrScalar(resp, "stderr")
            ?? resp.GetRawText(),
        JsonValueKind.Undefined or JsonValueKind.Array or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null => resp.GetRawText(),
        _ => resp.GetRawText(),
    };

    private static string ExtractExitCode(string text, JsonElement resp)
    {
        var match = ExitCodeRegex.Match(text);
        if (match.Success)
        {
            return match.Groups["n"].Value;
        }

        if (resp.ValueKind == JsonValueKind.Object)
        {
            var fromObj = CodecJson.GetStringOrScalar(resp, "exit_code")
                ?? CodecJson.GetStringOrScalar(resp, "exitCode");
            if (!string.IsNullOrEmpty(fromObj))
            {
                return fromObj;
            }
        }

        return "0";
    }

    private static string JoinArray(JsonElement arr)
    {
        var parts = new List<string>();
        foreach (var item in arr.EnumerateArray())
        {
            parts.Add(ScalarText(item));
        }

        return string.Join(' ', parts);
    }

    private static string ScalarText(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString() ?? string.Empty;
        }

        return element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            ? string.Empty
            : element.GetRawText();
    }

    [GeneratedRegex(@"(?:Exit code:|Process exited with code) *(?<n>-?[0-9]+)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 250)]
    private static partial Regex ExitCodeRegex { get; }
}
