using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>
/// OpenAI Codex CLI protocol codec matching 'config/hooks/adapters/codex.sh':
/// normalizes shell/agent tool aliases, extracts 'aw_tool_failed' from nonzero shell exit codes,
/// strips bare 'permissionDecision: "allow"' without 'updatedInput', and writes exit-2 reasons to stderr.
/// </summary>
/// <param name="json">Depth-bounded JSON engine.</param>
/// <param name="failOpen">Fail-open log writer.</param>
public sealed class CodexCodec(IHookJsonEngine json, IFailOpenLogWriter failOpen) : IHookProtocolCodec
{
    /// <inheritdoc />
    public ProviderKind Provider => ProviderKind.Codex;

    /// <inheritdoc />
    public HookEnvelope Decode(string rawInput, HookExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (doc, failed, cause) = CodecJson.ParseHostPayload(rawInput, json);
        using (doc)
        {
            if (failed && cause is not null)
            {
                failOpen.Write(new FailOpenRecord("codex-adapter", cause, ProviderKind.Codex));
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
            return new EncodedHookOutput(2, string.Empty, FormatDenyReason(envelope.Event, decision.Reason, hookLabel));
        }

        if (decision.RawJsonOutput is not null)
        {
            return new EncodedHookOutput(0, FilterCodexJson(decision.RawJsonOutput, envelope.RewriteAllowed), decision.StderrText ?? string.Empty);
        }

        return EncodeNonRaw(envelope, decision);
    }

    /// <inheritdoc />
    public EncodedHookOutput EncodeFailOpen(HookEventKind? eventKind, string? rawEventName) =>
        new(0, string.Empty, string.Empty);

    private static HookEnvelope BuildEnvelope(JsonElement root, string rawInput, HookExecutionOptions options, bool failed)
    {
        var rawEvent = ResolveEventName(root, options);
        var origTool = CodecJson.GetString(root, "tool_name") ?? string.Empty;
        var isShell = CodexCanonicalWriter.IsShellTool(origTool);
        var isAgent = CodexCanonicalWriter.IsAgentTool(origTool);
        var normTool = isShell ? "Bash" : isAgent ? "Agent" : CodecJson.NullIfEmpty(origTool);
        var command = isShell ? CodexCanonicalWriter.ExtractShellCommand(root) : null;
        var (toolFailed, errorText) = CodexCanonicalWriter.ExtractPostToolFailure(rawEvent, normTool, root);
        var dropTranscript = string.Equals(rawEvent, "Stop", StringComparison.Ordinal)
            || string.Equals(rawEvent, "SubagentStop", StringComparison.Ordinal);
        var state = new CodexNormalized(rawEvent, normTool, isShell, isAgent, command, dropTranscript, toolFailed, errorText);
        var canonicalJson = options.RawMode ? (failed ? "{}" : rawInput) : CodexCanonicalWriter.WriteCanonical(root, state);

        return new HookEnvelope
        {
            Provider = ProviderKind.Codex,
            Event = ResolveEventKind(rawEvent, options),
            RawEventName = rawEvent,
            CanonicalJson = canonicalJson,
            SessionId = CodecJson.ParseSafeId(CodecJson.GetString(root, "session_id")),
            WorkingDirectory = CodecJson.GetString(root, "cwd"),
            ToolName = normTool,
            OriginalToolName = CodecJson.NullIfEmpty(origTool),
            Command = command,
            ToolFailed = toolFailed,
            ErrorMessage = errorText,
            Prompt = CodecJson.GetString(root, "prompt"),
            LastAssistantMessage = CodecJson.GetString(root, "last_assistant_message"),
            StopHookActive = CodecJson.GetBool(root, "stop_hook_active"),
            TranscriptPath = dropTranscript ? null : CodecJson.GetString(root, "transcript_path"),
            RewriteAllowed = CodexCanonicalWriter.IsRewriteAllowed(origTool, root),
            InputFailOpenLogged = failed,
        };
    }

    private static EncodedHookOutput EncodeNonRaw(HookEnvelope envelope, HookDecision decision)
    {
        var stderr = decision.StderrText ?? string.Empty;
        if (!string.IsNullOrEmpty(decision.PlainTextOutput))
        {
            var keep = envelope.Event is HookEventKind.SessionStart or HookEventKind.UserPromptSubmit or HookEventKind.SubagentStart;
            return new EncodedHookOutput(0, keep ? decision.PlainTextOutput : string.Empty, stderr);
        }

        var hasRewrite = HasAllowedRewrite(envelope, decision);
        if (decision.Verdict == HookVerdict.Allow && !hasRewrite && string.IsNullOrEmpty(decision.AdditionalContext))
        {
            return new EncodedHookOutput(0, string.Empty, stderr);
        }

        var outputJson = CodecJson.WriteJson(writer => WriteSynthesizedJson(writer, envelope, decision, hasRewrite));
        return new EncodedHookOutput(0, string.Equals(outputJson, "{}", StringComparison.Ordinal) ? string.Empty : outputJson, stderr);
    }

    private static bool HasAllowedRewrite(HookEnvelope envelope, HookDecision decision) =>
        envelope.RewriteAllowed && (!string.IsNullOrEmpty(decision.UpdatedCommand) || !string.IsNullOrEmpty(decision.UpdatedInputJson));

    private static void WriteSynthesizedJson(Utf8JsonWriter writer, HookEnvelope envelope, HookDecision decision, bool hasRewrite)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("hookSpecificOutput");
        writer.WriteStartObject();
        writer.WriteString("hookEventName", HookEventKindNames.ToCanonicalName(envelope.Event));
        if (decision.Verdict == HookVerdict.Ask)
        {
            writer.WriteString("permissionDecision", "ask");
        }
        else if (decision.Verdict == HookVerdict.Allow && hasRewrite)
        {
            writer.WriteString("permissionDecision", "allow");
        }

        if (!string.IsNullOrEmpty(decision.Reason) && decision.Verdict != HookVerdict.Allow)
        {
            writer.WriteString("permissionDecisionReason", decision.Reason);
        }

        if (!string.IsNullOrEmpty(decision.AdditionalContext))
        {
            writer.WriteString("additionalContext", decision.AdditionalContext);
        }

        if (hasRewrite)
        {
            WriteUpdatedInput(writer, decision);
        }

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

        writer.WritePropertyName("updatedInput");
        writer.WriteStartObject();
        writer.WriteString("command", decision.UpdatedCommand);
        writer.WriteEndObject();
    }

    private string FilterCodexJson(string rawJson, bool rewriteAllowed)
    {
        var parsed = json.ParseObject(rawJson);
        if (!parsed.IsSuccess)
        {
            return string.Empty;
        }

        using var doc = parsed.Value;
        var rewritten = CodecJson.WriteJson(writer => WriteFilteredRoot(writer, doc.RootElement, rewriteAllowed));
        return string.Equals(rewritten, "{}", StringComparison.Ordinal) ? string.Empty : rewritten;
    }

    private static void WriteFilteredRoot(Utf8JsonWriter writer, JsonElement root, bool rewriteAllowed)
    {
        writer.WriteStartObject();
        foreach (var prop in root.EnumerateObject())
        {
            if (string.Equals(prop.Name, "hookSpecificOutput", StringComparison.Ordinal) && prop.Value.ValueKind == JsonValueKind.Object)
            {
                WriteFilteredHookSpecific(writer, prop.Value, rewriteAllowed);
            }
            else
            {
                prop.WriteTo(writer);
            }
        }

        writer.WriteEndObject();
    }

    private static void WriteFilteredHookSpecific(Utf8JsonWriter writer, JsonElement h, bool rewriteAllowed)
    {
        var hasUpdated = rewriteAllowed && h.TryGetProperty("updatedInput", out _);
        var stripAllow = string.Equals(CodecJson.GetString(h, "permissionDecision"), "allow", StringComparison.Ordinal) && !hasUpdated;
        var kept = CollectKeptProperties(h, rewriteAllowed, stripAllow);
        if (kept.Count == 0 || (kept.Count == 1 && string.Equals(kept[0].Name, "hookEventName", StringComparison.Ordinal)))
        {
            return;
        }

        writer.WritePropertyName("hookSpecificOutput");
        writer.WriteStartObject();
        foreach (var p in kept)
        {
            p.WriteTo(writer);
        }

        writer.WriteEndObject();
    }

    private static List<JsonProperty> CollectKeptProperties(JsonElement h, bool rewriteAllowed, bool stripAllow)
    {
        var kept = new List<JsonProperty>();
        foreach (var p in h.EnumerateObject())
        {
            if (ShouldSkipCodexProperty(p.Name, rewriteAllowed, stripAllow))
            {
                continue;
            }

            kept.Add(p);
        }

        return kept;
    }

    private static bool ShouldSkipCodexProperty(string name, bool rewriteAllowed, bool stripAllow) =>
        (!rewriteAllowed && string.Equals(name, "updatedInput", StringComparison.Ordinal))
        || (stripAllow && (string.Equals(name, "permissionDecision", StringComparison.Ordinal)
            || string.Equals(name, "permissionDecisionReason", StringComparison.Ordinal)));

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
        options.Event ?? (HookEventKindNames.TryParseAny(rawEvent, out var kind) ? kind : HookEventKind.PreToolUse);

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
