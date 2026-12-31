using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>
/// Claude Code protocol codec.
/// Neutral allow and fail-open always emit empty stdout with exit code 0 (never bare 'permissionDecision: "allow"').
/// </summary>
/// <param name="json">Depth-bounded JSON engine.</param>
/// <param name="failOpen">Fail-open log writer.</param>
public sealed class ClaudeCodec(IHookJsonEngine json, IFailOpenLogWriter failOpen) : IHookProtocolCodec
{
    /// <inheritdoc />
    public ProviderKind Provider => ProviderKind.Claude;

    /// <inheritdoc />
    public HookEnvelope Decode(string rawInput, HookExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (doc, failed, cause) = CodecJson.ParseHostPayload(rawInput, json);
        using (doc)
        {
            if (failed && cause is not null)
            {
                failOpen.Write(new FailOpenRecord("claude-adapter", cause, ProviderKind.Claude));
            }

            return BuildEnvelope(doc.RootElement, rawInput, options, failed);
        }
    }

    /// <inheritdoc />
    public EncodedHookOutput Encode(HookEnvelope envelope, HookDecision decision, string? hookLabel)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(decision);

        if (decision.IsFailOpen)
        {
            return new EncodedHookOutput(0, string.Empty, decision.StderrText ?? string.Empty);
        }

        if (decision.ExitedTwo || (decision.Verdict == HookVerdict.Deny && decision.RawJsonOutput is null))
        {
            var reason = FormatDenyReason(envelope.Event, decision.Reason, hookLabel);
            return new EncodedHookOutput(2, string.Empty, reason);
        }

        if (decision.RawJsonOutput is not null)
        {
            return new EncodedHookOutput(0, StripBareAllow(decision.RawJsonOutput), decision.StderrText ?? string.Empty);
        }

        return EncodeSynthesized(envelope, decision);
    }

    /// <inheritdoc />
    public EncodedHookOutput EncodeFailOpen(HookEventKind? eventKind, string? rawEventName) =>
        new(0, string.Empty, string.Empty);

    private static HookEnvelope BuildEnvelope(JsonElement root, string rawInput, HookExecutionOptions options, bool failed)
    {
        var rawEvent = ResolveEventName(root, options);
        var rawSid = CodecJson.GetString(root, "session_id");
        var canonicalJson = options.RawMode ? (failed ? "{}" : rawInput) : BuildCanonicalJson(root, rawSid, rawEvent);

        return new HookEnvelope
        {
            Provider = ProviderKind.Claude,
            Event = ResolveEventKind(rawEvent, options),
            RawEventName = rawEvent,
            CanonicalJson = canonicalJson,
            SessionId = CodecJson.ParseSafeId(rawSid),
            WorkingDirectory = CodecJson.GetString(root, "cwd"),
            ToolName = CodecJson.GetString(root, "tool_name"),
            OriginalToolName = CodecJson.GetString(root, "tool_name"),
            Command = ExtractCommand(root),
            ErrorMessage = CodecJson.GetStringOrScalar(root, "error"),
            IsInterrupt = CodecJson.GetBool(root, "is_interrupt"),
            Prompt = CodecJson.GetString(root, "prompt"),
            LastAssistantMessage = CodecJson.GetString(root, "last_assistant_message"),
            StopHookActive = CodecJson.GetBool(root, "stop_hook_active"),
            TranscriptPath = CodecJson.GetString(root, "transcript_path"),
            RewriteAllowed = true,
            InputFailOpenLogged = failed,
        };
    }

    private static EncodedHookOutput EncodeSynthesized(HookEnvelope envelope, HookDecision decision)
    {
        var hasUpdated = !string.IsNullOrEmpty(decision.UpdatedCommand) || !string.IsNullOrEmpty(decision.UpdatedInputJson);
        var hasContext = !string.IsNullOrEmpty(decision.AdditionalContext);
        var hasSystem = !string.IsNullOrEmpty(decision.SystemMessage);

        if (decision.Verdict == HookVerdict.Allow && !hasUpdated && !hasContext && !hasSystem)
        {
            var plain = string.IsNullOrEmpty(decision.PlainTextOutput) ? string.Empty : decision.PlainTextOutput;
            return new EncodedHookOutput(0, plain, decision.StderrText ?? string.Empty);
        }

        var outputJson = CodecJson.WriteJson(writer => WriteHookSpecificJson(writer, envelope, decision, hasUpdated));
        return new EncodedHookOutput(0, outputJson, decision.StderrText ?? string.Empty);
    }

    private static void WriteHookSpecificJson(Utf8JsonWriter writer, HookEnvelope envelope, HookDecision decision, bool hasUpdated)
    {
        writer.WriteStartObject();
        if (!string.IsNullOrEmpty(decision.SystemMessage))
        {
            writer.WriteString("systemMessage", decision.SystemMessage);
        }

        writer.WritePropertyName("hookSpecificOutput");
        writer.WriteStartObject();
        writer.WriteString("hookEventName", HookEventKindNames.ToCanonicalName(envelope.Event));
        if (decision.Verdict == HookVerdict.Ask)
        {
            writer.WriteString("permissionDecision", "ask");
        }
        else if (decision.Verdict == HookVerdict.Allow && hasUpdated)
        {
            writer.WriteString("permissionDecision", "allow");
        }

        if (!string.IsNullOrEmpty(decision.Reason))
        {
            writer.WriteString("permissionDecisionReason", decision.Reason);
        }

        if (!string.IsNullOrEmpty(decision.AdditionalContext))
        {
            writer.WriteString("additionalContext", decision.AdditionalContext);
        }

        WriteUpdatedInput(writer, decision);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteUpdatedInput(Utf8JsonWriter writer, HookDecision decision)
    {
        if (!string.IsNullOrEmpty(decision.UpdatedInputJson))
        {
            using var doc = JsonDocument.Parse(decision.UpdatedInputJson);
            writer.WritePropertyName("updatedInput");
            doc.RootElement.WriteTo(writer);
            return;
        }

        if (!string.IsNullOrEmpty(decision.UpdatedCommand))
        {
            writer.WritePropertyName("updatedInput");
            writer.WriteStartObject();
            writer.WriteString("command", decision.UpdatedCommand);
            writer.WriteEndObject();
        }
    }

    private string StripBareAllow(string rawJson)
    {
        var parsed = json.ParseObject(rawJson);
        if (!parsed.IsSuccess)
        {
            return rawJson;
        }

        using var doc = parsed.Value;
        var root = doc.RootElement;
        if (!IsBareAllow(root))
        {
            return rawJson;
        }

        var rewritten = CodecJson.WriteJson(writer => WriteWithoutBareAllow(writer, root));
        return string.Equals(rewritten, "{}", StringComparison.Ordinal) ? string.Empty : rewritten;
    }

    private static bool IsBareAllow(JsonElement root) =>
        root.TryGetProperty("hookSpecificOutput", out var h)
        && h.ValueKind == JsonValueKind.Object
        && string.Equals(CodecJson.GetString(h, "permissionDecision"), "allow", StringComparison.Ordinal)
        && !h.TryGetProperty("updatedInput", out _);

    private static void WriteWithoutBareAllow(Utf8JsonWriter writer, JsonElement root)
    {
        writer.WriteStartObject();
        foreach (var prop in root.EnumerateObject())
        {
            if (string.Equals(prop.Name, "hookSpecificOutput", StringComparison.Ordinal) && prop.Value.ValueKind == JsonValueKind.Object)
            {
                WriteFilteredHookSpecific(writer, prop.Value);
            }
            else
            {
                prop.WriteTo(writer);
            }
        }

        writer.WriteEndObject();
    }

    private static void WriteFilteredHookSpecific(Utf8JsonWriter writer, JsonElement h)
    {
        var remaining = new List<JsonProperty>();
        foreach (var p in h.EnumerateObject())
        {
            if (!string.Equals(p.Name, "permissionDecision", StringComparison.Ordinal)
                && !string.Equals(p.Name, "permissionDecisionReason", StringComparison.Ordinal))
            {
                remaining.Add(p);
            }
        }

        if (remaining.Count == 0 || (remaining.Count == 1 && string.Equals(remaining[0].Name, "hookEventName", StringComparison.Ordinal)))
        {
            return;
        }

        writer.WritePropertyName("hookSpecificOutput");
        writer.WriteStartObject();
        foreach (var p in remaining)
        {
            p.WriteTo(writer);
        }

        writer.WriteEndObject();
    }

    private static string BuildCanonicalJson(JsonElement root, string? rawSid, string rawEvent) =>
        CodecJson.WriteJson(writer =>
        {
            writer.WriteStartObject();
            CodecJson.WriteNullableString(writer, "session_id", rawSid);
            writer.WriteString("hook_event_name", rawEvent);
            CodecJson.CopyOtherProperties(writer, root, new HashSet<string>(StringComparer.Ordinal) { "session_id", "hook_event_name" });
            writer.WriteEndObject();
        });

    private static string ResolveEventName(JsonElement root, HookExecutionOptions options)
    {
        if (!string.IsNullOrEmpty(options.ExplicitEventName))
        {
            return options.ExplicitEventName;
        }

        return CodecJson.GetString(root, "hook_event_name") is { Length: > 0 } fromJson
            ? fromJson
            : (options.Event is { } ev ? HookEventKindNames.ToCanonicalName(ev) : string.Empty);
    }

    private static HookEventKind ResolveEventKind(string rawEvent, HookExecutionOptions options) =>
        options.Event ?? (HookEventKindNames.TryParseAny(rawEvent, out var parsed) ? parsed : HookEventKind.PreToolUse);

    private static string? ExtractCommand(JsonElement root) =>
        root.TryGetProperty("tool_input", out var input) && input.ValueKind == JsonValueKind.Object
            ? CodecJson.GetString(input, "command")
            : null;

    private static string FormatDenyReason(HookEventKind ev, string? reason, string? hookLabel)
    {
        if (!string.IsNullOrEmpty(reason))
        {
            return reason;
        }

        return ev is HookEventKind.Stop or HookEventKind.SubagentStop
            ? "Continue working on the task."
            : $"Blocked by {hookLabel ?? "aw-hook"}.";
    }
}
