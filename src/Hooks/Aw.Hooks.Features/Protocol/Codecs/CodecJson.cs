using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Features.Protocol.Codecs;

/// <summary>Low-allocation JSON reading and writing utilities shared by the four provider codecs.</summary>
internal static class CodecJson
{
    private static readonly JsonWriterOptions _writerOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    internal static string WriteJson(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer, _writerOptions))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static string? GetString(JsonElement obj, string propertyName) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(propertyName, out var prop)
        && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    internal static string? GetStringOrScalar(JsonElement obj, string propertyName) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(propertyName, out var prop)
            ? prop.ValueKind switch
            {
                JsonValueKind.String => prop.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => prop.GetRawText(),
                _ => prop.GetRawText(),
            }
            : null;

    internal static bool GetBool(JsonElement obj, string propertyName) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(propertyName, out var prop)
        && prop.ValueKind == JsonValueKind.True;

    internal static int GetInt(JsonElement obj, string propertyName, int fallback = 0)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(propertyName, out var prop))
        {
            return fallback;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var val))
        {
            return val;
        }

        if (prop.ValueKind == JsonValueKind.String
            && int.TryParse(prop.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return fallback;
    }

    internal static string? FirstStringInArray(JsonElement obj, string propertyName)
    {
        if (obj.ValueKind != JsonValueKind.Object
            || !obj.TryGetProperty(propertyName, out var arr)
            || arr.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
            {
                return s;
            }
        }

        return null;
    }

    internal static SafeId? ParseSafeId(string? raw) =>
        SafeId.TryFrom(raw ?? string.Empty, out var id) ? id : null;

    internal static string? NullIfEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? null : value;

    internal static void WriteNullableString(Utf8JsonWriter writer, string propertyName, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(propertyName);
        }
        else
        {
            writer.WriteString(propertyName, value);
        }
    }

    internal static void WriteJsonishProperty(Utf8JsonWriter writer, string propertyName, JsonElement? source, IHookJsonEngine jsonEngine)
    {
        writer.WritePropertyName(propertyName);
        if (source is not { } elem || elem.ValueKind == JsonValueKind.Undefined)
        {
            writer.WriteNullValue();
            return;
        }

        if (elem.ValueKind == JsonValueKind.String && elem.GetString() is { } text)
        {
            using var parsed = jsonEngine.TryParseAny(text);
            if (parsed is not null)
            {
                parsed.RootElement.WriteTo(writer);
                return;
            }
        }

        elem.WriteTo(writer);
    }

    internal static void CopyOtherProperties(Utf8JsonWriter writer, JsonElement root, IReadOnlySet<string> excluded)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var prop in root.EnumerateObject())
        {
            if (!excluded.Contains(prop.Name))
            {
                prop.WriteTo(writer);
            }
        }
    }

    internal static (JsonDocument Doc, bool Failed, string? FailOpenCause) ParseHostPayload(
        string rawInput,
        IHookJsonEngine jsonEngine)
    {
        if (string.IsNullOrEmpty(rawInput))
        {
            return (JsonDocument.Parse("{}"), true, FailOpenCauses.EmptyInput);
        }

        var parsed = jsonEngine.ParseObject(rawInput);
        if (parsed.IsSuccess)
        {
            return (parsed.Value, false, null);
        }

        var cause = parsed.Error.Message.Contains("maximum configured depth", StringComparison.OrdinalIgnoreCase)
            ? FailOpenCauses.PayloadTooDeep
            : FailOpenCauses.InputUnparsable;
        return (JsonDocument.Parse("{}"), true, cause);
    }

    internal static HookEnvelope DecodePayload(
        string rawInput,
        HookExecutionOptions options,
        IHookJsonEngine jsonEngine,
        IFailOpenLogWriter failOpen,
        Func<JsonElement, string, HookExecutionOptions, bool, HookEnvelope> buildEnvelope)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (doc, failed, cause) = ParseHostPayload(rawInput, jsonEngine);
        using (doc)
        {
            if (failed && cause is not null)
            {
                var adapterHook = options.Only?.Count == 1 ? options.Only.First() : $"{ProviderKindNames.ToWireName(options.Provider)}-adapter";
                failOpen.Write(new FailOpenRecord(adapterHook, cause, options.Provider));
            }

            return buildEnvelope(doc.RootElement, rawInput, options, failed);
        }
    }

    internal static string ResolveEventName(
        JsonElement root,
        HookExecutionOptions options,
        ProviderKind provider,
        bool checkCamelCase = false)
    {
        if (!string.IsNullOrEmpty(options.ExplicitEventName))
        {
            return NormalizeExplicitEventName(provider, options.ExplicitEventName);
        }

        if (checkCamelCase && GetString(root, "hookEventName") is { Length: > 0 } camelEvent)
        {
            return camelEvent;
        }

        if (GetString(root, "hook_event_name") is { Length: > 0 } snakeEvent)
        {
            return snakeEvent;
        }

        return options.Event is { } ev ? HookEventKindNames.ToProviderEventName(provider, ev) : string.Empty;
    }

    internal static HookEventKind ResolveEventKind(string rawEvent, HookExecutionOptions options) =>
        options.Event ?? (HookEventKindNames.TryParseAny(rawEvent, out var kind) ? kind : HookEventKind.PreToolUse);

    internal static string ResolveFailOpenEventName(ProviderKind provider, HookEventKind? eventKind, string? rawEventName) =>
        !string.IsNullOrEmpty(rawEventName)
            ? NormalizeExplicitEventName(provider, rawEventName)
            : eventKind is { } kind ? HookEventKindNames.ToProviderEventName(provider, kind) : string.Empty;

    internal static string NormalizeExplicitEventName(ProviderKind provider, string explicitEvent) =>
        HookEventKindNames.TryParseCliSlug(explicitEvent, out var kind)
            ? HookEventKindNames.ToProviderEventName(provider, kind)
            : explicitEvent;

    internal static string FormatDenyReason(HookEventKind ev, string? reason, string? hookLabel)
    {
        if (!string.IsNullOrEmpty(reason))
        {
            return reason;
        }

        return ev is HookEventKind.Stop or HookEventKind.SubagentStop
            ? "Continue working on the task."
            : $"Blocked by {hookLabel ?? "aw-hook"}.";
    }

    internal static (JsonDocument? Doc, string? Command) ResolveUpdatedInput(HookDecision decision, IHookJsonEngine jsonEngine)
    {
        if (!string.IsNullOrEmpty(decision.UpdatedInputJson))
        {
            var parsed = jsonEngine.ParseObject(decision.UpdatedInputJson);
            if (parsed.IsSuccess)
            {
                return (parsed.Value, null);
            }
        }

        return (null, string.IsNullOrEmpty(decision.UpdatedCommand) ? null : decision.UpdatedCommand);
    }

    internal static void WriteResolvedUpdatedInput(Utf8JsonWriter writer, JsonDocument? doc, string? command)
    {
        if (doc is not null)
        {
            writer.WritePropertyName("updatedInput");
            doc.RootElement.WriteTo(writer);
        }
        else if (command is not null)
        {
            writer.WritePropertyName("updatedInput");
            writer.WriteStartObject();
            writer.WriteString("command", command);
            writer.WriteEndObject();
        }
    }

    internal static void WriteMergedObject(Utf8JsonWriter writer, JsonElement baseObj, JsonElement overlayObj)
    {
        var overlayKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in overlayObj.EnumerateObject())
        {
            _ = overlayKeys.Add(prop.Name);
        }

        writer.WriteStartObject();
        foreach (var prop in baseObj.EnumerateObject())
        {
            if (!overlayKeys.Contains(prop.Name))
            {
                prop.WriteTo(writer);
            }
        }

        foreach (var prop in overlayObj.EnumerateObject())
        {
            prop.WriteTo(writer);
        }

        writer.WriteEndObject();
    }
}
