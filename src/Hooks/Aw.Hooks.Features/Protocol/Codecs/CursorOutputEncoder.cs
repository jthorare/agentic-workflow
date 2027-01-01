using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Encodes canonical <see cref="HookDecision"/> outcomes into Cursor's per-event JSON contract.</summary>
internal static class CursorOutputEncoder
{
    private static readonly HashSet<string> _permissionEvents = new(StringComparer.Ordinal)
    {
        "beforeShellExecution", "beforeMCPExecution", "preToolUse",
        "subagentStart", "beforeReadFile", "beforeTabFileRead",
    };

    internal static string DefaultOutput(string rawEvent)
    {
        if (_permissionEvents.Contains(rawEvent))
        {
            return "{\"permission\":\"allow\"}";
        }

        return rawEvent == "beforeSubmitPrompt" ? "{\"continue\":true}" : "{}";
    }

    internal static string Encode(HookEnvelope envelope, HookDecision decision, string hookLabel, IHookJsonEngine json)
    {
        var ev = envelope.RawEventName;
        var reason = !string.IsNullOrEmpty(decision.Reason) ? decision.Reason : (decision.ExitedTwo ? $"Blocked by {hookLabel}." : string.Empty);

        if (_permissionEvents.Contains(ev))
        {
            return EncodePermission(envelope, decision, reason, json);
        }

        return ev switch
        {
            "beforeSubmitPrompt" => EncodeSubmitPrompt(decision, reason),
            "stop" or "subagentStop" => EncodeStop(decision, decision.Reason ?? string.Empty),
            "sessionStart" => EncodeSessionStart(decision),
            "postToolUse" or "postToolUseFailure" => EncodePostTool(decision),
            _ => "{}",
        };
    }

    private static string EncodePermission(HookEnvelope envelope, HookDecision decision, string reason, IHookJsonEngine json)
    {
        if (decision.Verdict == HookVerdict.Deny)
        {
            return CodecJson.WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteString("permission", "deny");
                w.WriteString("user_message", reason);
                w.WriteString("agent_message", reason);
                w.WriteEndObject();
            });
        }

        if (decision.Verdict == HookVerdict.Ask
            && (string.Equals(envelope.RawEventName, "beforeShellExecution", StringComparison.Ordinal)
                || string.Equals(envelope.RawEventName, "beforeMCPExecution", StringComparison.Ordinal)))
        {
            return CodecJson.WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteString("permission", "ask");
                if (!string.IsNullOrEmpty(reason))
                {
                    w.WriteString("user_message", reason);
                    w.WriteString("agent_message", reason);
                }

                w.WriteEndObject();
            });
        }

        return EncodePermissionAllow(envelope, decision, json);
    }

    private static string EncodePermissionAllow(HookEnvelope envelope, HookDecision decision, IHookJsonEngine json) =>
        CodecJson.WriteJson(w =>
        {
            w.WriteStartObject();
            w.WriteString("permission", "allow");
            WriteUpdatedInput(w, envelope, decision, json);
            if (!string.IsNullOrEmpty(decision.SystemMessage))
            {
                w.WriteString("user_message", decision.SystemMessage);
            }

            if (!string.IsNullOrEmpty(decision.AdditionalContext))
            {
                w.WriteString("agent_message", decision.AdditionalContext);
            }

            w.WriteEndObject();
        });

    private static void WriteUpdatedInput(Utf8JsonWriter writer, HookEnvelope envelope, HookDecision decision, IHookJsonEngine json)
    {
        if (envelope.RawEventName != "preToolUse" || string.IsNullOrEmpty(envelope.RawOriginalToolInputJson))
        {
            return;
        }

        var overlayJson = ResolveOverlayJson(decision);
        if (overlayJson is null)
        {
            return;
        }

        var origRes = json.ParseObject(envelope.RawOriginalToolInputJson);
        var overlayRes = json.ParseObject(overlayJson);
        if (!origRes.IsSuccess || !overlayRes.IsSuccess)
        {
            if (origRes.IsSuccess)
            {
                origRes.Value.Dispose();
            }

            if (overlayRes.IsSuccess)
            {
                overlayRes.Value.Dispose();
            }

            return;
        }

        using var origDoc = origRes.Value;
        using var overlayDoc = overlayRes.Value;
        writer.WritePropertyName("updated_input");
        CodecJson.WriteMergedObject(writer, origDoc.RootElement, overlayDoc.RootElement);
    }

    private static string? ResolveOverlayJson(HookDecision decision)
    {
        if (!string.IsNullOrEmpty(decision.UpdatedInputJson))
        {
            return decision.UpdatedInputJson;
        }

        if (!string.IsNullOrEmpty(decision.UpdatedCommand))
        {
            return CodecJson.WriteJson(w => { w.WriteStartObject(); w.WriteString("command", decision.UpdatedCommand); w.WriteEndObject(); });
        }

        return null;
    }

    private static string EncodeSubmitPrompt(HookDecision decision, string reason) =>
        decision.Verdict == HookVerdict.Deny
            ? CodecJson.WriteJson(w => { w.WriteStartObject(); w.WriteBoolean("continue", value: false); w.WriteString("user_message", string.IsNullOrEmpty(reason) ? "Blocked." : reason); w.WriteEndObject(); })
            : "{\"continue\":true}";

    private static string EncodeStop(HookDecision decision, string reason) =>
        decision.Verdict == HookVerdict.Deny
            ? CodecJson.WriteJson(w => { w.WriteStartObject(); w.WriteString("followup_message", string.IsNullOrEmpty(reason) ? "Continue working on the task." : reason); w.WriteEndObject(); })
            : "{}";

    private static string EncodeSessionStart(HookDecision decision)
    {
        var ctx = !string.IsNullOrEmpty(decision.AdditionalContext)
            ? decision.AdditionalContext
            : (decision.RawJsonOutput is null ? decision.PlainTextOutput ?? string.Empty : string.Empty);
        return string.IsNullOrEmpty(ctx)
            ? "{}"
            : CodecJson.WriteJson(w => { w.WriteStartObject(); w.WriteString("additional_context", ctx); w.WriteEndObject(); });
    }

    private static string EncodePostTool(HookDecision decision)
    {
        var ctx = decision.ExitedTwo ? (decision.Reason ?? string.Empty) : (decision.AdditionalContext ?? string.Empty);
        return string.IsNullOrEmpty(ctx)
            ? "{}"
            : CodecJson.WriteJson(w => { w.WriteStartObject(); w.WriteString("additional_context", ctx); w.WriteEndObject(); });
    }
}
