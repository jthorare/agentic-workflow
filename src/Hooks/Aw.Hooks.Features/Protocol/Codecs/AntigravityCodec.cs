using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>
/// Antigravity CLI ('agy') protocol codec matching 'config/hooks/adapters/antigravity.sh':
/// decodes camelCase 'hookEventName' / 'toolCall', short-circuits 'PreInvocation' when
/// 'invocationNum &gt; 0', and always emits an explicit 'decision' on 'PreToolUse'.
/// </summary>
/// <param name="json">Depth-bounded JSON engine.</param>
/// <param name="failOpen">Fail-open log writer.</param>
public sealed class AntigravityCodec(IHookJsonEngine json, IFailOpenLogWriter failOpen) : IHookProtocolCodec
{
    /// <inheritdoc />
    public ProviderKind Provider => ProviderKind.Antigravity;

    /// <inheritdoc />
    public HookEnvelope Decode(string rawInput, HookExecutionOptions options) =>
        CodecJson.DecodePayload(rawInput, options, json, failOpen, BuildEnvelope);

    /// <inheritdoc />
    public EncodedHookOutput Encode(HookEnvelope envelope, HookDecision decision, string? hookLabel)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(decision);

        if (envelope.ShortCircuit)
        {
            return new EncodedHookOutput(0, "{}", string.Empty);
        }

        if (decision.IsFailOpen)
        {
            return new EncodedHookOutput(0, DefaultOutput(envelope.RawEventName), decision.StderrText ?? string.Empty);
        }

        var outputJson = EncodeByEvent(envelope, decision, hookLabel ?? "aw-hook");
        var stderr = decision.ExitedTwo ? string.Empty : decision.StderrText ?? string.Empty;
        return new EncodedHookOutput(0, outputJson, stderr);
    }

    /// <inheritdoc />
    public EncodedHookOutput EncodeFailOpen(HookEventKind? eventKind, string? rawEventName)
    {
        var ev = CodecJson.ResolveFailOpenEventName(ProviderKind.Antigravity, eventKind, rawEventName);
        return new EncodedHookOutput(0, DefaultOutput(ev), string.Empty);
    }

    private static HookEnvelope BuildEnvelope(JsonElement root, string rawInput, HookExecutionOptions options, bool failed)
    {
        var rawEvent = CodecJson.ResolveEventName(root, options, ProviderKind.Antigravity, checkCamelCase: true);
        var state = ExtractState(root, rawEvent);
        var shortCircuit = !options.RawMode && string.Equals(rawEvent, "PreInvocation", StringComparison.Ordinal) && CodecJson.GetInt(root, "invocationNum") != 0;
        var canonicalJson = options.RawMode ? (failed ? "{}" : rawInput) : AntigravityCanonicalWriter.WriteCanonical(root, state);

        return new HookEnvelope
        {
            Provider = ProviderKind.Antigravity,
            Event = CodecJson.ResolveEventKind(rawEvent, options),
            RawEventName = rawEvent,
            CanonicalJson = canonicalJson,
            SessionId = CodecJson.ParseSafeId(state.SessionId),
            WorkingDirectory = state.Cwd,
            ToolName = state.NormTool,
            OriginalToolName = state.OrigTool,
            Command = state.Command,
            ErrorMessage = state.ErrorText,
            Prompt = state.Prompt,
            StopHookActive = state.StopActive,
            TranscriptPath = null,
            RewriteAllowed = string.Equals(state.OrigTool, "run_command", StringComparison.Ordinal),
            ShortCircuit = shortCircuit,
            InputFailOpenLogged = failed,
        };
    }

    private static AntigravityNormalized ExtractState(JsonElement root, string rawEvent)
    {
        var sid = CodecJson.GetString(root, "conversationId") ?? CodecJson.GetString(root, "session_id");
        var cwd = CodecJson.NullIfEmpty(CodecJson.GetString(root, "cwd")) ?? CodecJson.FirstStringInArray(root, "workspacePaths");
        var (origTool, normTool, command) = AntigravityCanonicalWriter.ExtractToolInfo(root);
        var isPreInv = string.Equals(rawEvent, "PreInvocation", StringComparison.Ordinal);
        return new AntigravityNormalized(
            rawEvent,
            isPreInv ? "UserPromptSubmit" : rawEvent,
            sid,
            cwd,
            origTool,
            normTool,
            command,
            isPreInv ? CodecJson.GetString(root, "lastUserInput") ?? string.Empty : null,
            string.Equals(rawEvent, "Stop", StringComparison.Ordinal) && CodecJson.GetBool(root, "continuationActive"),
            string.Equals(rawEvent, "PostToolUse", StringComparison.Ordinal) ? CodecJson.NullIfEmpty(CodecJson.GetStringOrScalar(root, "error")) : null);
    }

    private static string EncodeByEvent(HookEnvelope envelope, HookDecision decision, string hookLabel)
    {
        if (string.Equals(envelope.RawEventName, "PreToolUse", StringComparison.Ordinal))
        {
            return EncodePreToolUse(envelope, decision, hookLabel);
        }

        if (string.Equals(envelope.RawEventName, "SessionStart", StringComparison.Ordinal)
            || string.Equals(envelope.RawEventName, "PreInvocation", StringComparison.Ordinal))
        {
            var ctx = !string.IsNullOrEmpty(decision.AdditionalContext)
                ? decision.AdditionalContext
                : (decision.RawJsonOutput is null ? decision.PlainTextOutput ?? string.Empty : string.Empty);
            return string.IsNullOrWhiteSpace(ctx) ? "{}" : EncodeInjectSteps(ctx);
        }

        return "{}";
    }

    private static string EncodeInjectSteps(string ctx) =>
        CodecJson.WriteJson(w =>
        {
            w.WriteStartObject();
            w.WritePropertyName("injectSteps");
            w.WriteStartArray();
            w.WriteStartObject();
            w.WritePropertyName("systemMessage");
            w.WriteStartObject();
            w.WriteString("systemMessage", ctx);
            w.WriteEndObject();
            w.WriteEndObject();
            w.WriteEndArray();
            w.WriteEndObject();
        });

    private static string EncodePreToolUse(HookEnvelope envelope, HookDecision decision, string hookLabel)
    {
        var reason = !string.IsNullOrEmpty(decision.Reason)
            ? decision.Reason
            : (decision.ExitedTwo ? $"Blocked by {hookLabel}." : string.Empty);

        if (decision.Verdict is HookVerdict.Deny or HookVerdict.Ask)
        {
            return CodecJson.WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteString("decision", decision.Verdict == HookVerdict.Deny ? "deny" : "ask");
                if (!string.IsNullOrEmpty(reason))
                {
                    w.WriteString("reason", reason);
                }

                w.WriteEndObject();
            });
        }

        return CodecJson.WriteJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("decision", "allow");
            if (string.Equals(envelope.OriginalToolName, "run_command", StringComparison.Ordinal) && !string.IsNullOrEmpty(decision.UpdatedCommand))
            {
                w.WritePropertyName("overwrite");
                w.WriteStartObject();
                w.WriteString("CommandLine", decision.UpdatedCommand);
                w.WriteEndObject();
            }

            if (!string.IsNullOrEmpty(decision.AdditionalContext))
            {
                w.WriteString("reason", decision.AdditionalContext);
            }

            w.WriteEndObject();
        });
    }

    private static string DefaultOutput(string rawEvent) =>
        string.Equals(rawEvent, "PreToolUse", StringComparison.Ordinal) ? "{\"decision\":\"allow\"}" : "{}";
}
