using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.HookCosts;

/// <summary>The text of state.json and of the over flags. A state file that is missing, not JSON or of another version reads as empty: the next check judges every session again.</summary>
internal static class HookBudgetStateJson
{
    private const int Version = 1;

    internal static HookBudgetState Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return HookBudgetState.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || version.GetInt32() != Version)
            {
                return HookBudgetState.Empty;
            }

            var entries = root.TryGetProperty("over", out var over) && over.ValueKind == JsonValueKind.Array ? over.EnumerateArray().Select(Entry).OfType<HookOverEntry>().ToList() : [];
            return new HookBudgetState(Time(root, "checkedAt"), entries);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            return HookBudgetState.Empty;
        }
    }

    internal static string Write(HookBudgetState state)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            if (state.CheckedAt is { } at)
            {
                writer.WriteString("checkedAt", at.ToString("O", CultureInfo.InvariantCulture));
            }

            writer.WriteStartArray("over");
            foreach (var entry in state.Over)
            {
                writer.WriteStartObject();
                writer.WriteString("session", entry.Session);
                writer.WriteString("hook", entry.Hook);
                writer.WriteString("key", entry.Key);
                writer.WriteNumber("value", entry.Value);
                writer.WriteNumber("limit", entry.Limit);
                writer.WriteBoolean("flag", entry.Flag);
                writer.WriteString("since", entry.Since.ToString("O", CultureInfo.InvariantCulture));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>The first line of a flag whose hook the wrapper skips while the flag exists (config/lib/hook-cost.sh reads it).</summary>
    internal const string SkipLine = "enforce skip\n";

    /// <summary>
    /// One flag per session and hook with a flagged entry; its text is one "key value limit" line per budget, after the skip line when
    /// <paramref name="skips"/> says the hook is skipped in that session and it is over a budget that may skip (not only the watchdog kill one).
    /// </summary>
    internal static IReadOnlyList<HookOverFlag> Flags(IReadOnlyList<HookOverEntry> over, Func<string, string, bool> skips) =>
    [
        .. over
            .Where(static e => e.Flag)
            .GroupBy(static e => (e.Session, e.Hook))
            .Select(g => new HookOverFlag(g.Key.Session, g.Key.Hook, (g.Any(static e => HookBudgetRules.CanSkip(e.Key)) && skips(g.Key.Session, g.Key.Hook) ? SkipLine : string.Empty) + string.Concat(g.Select(static e => string.Create(CultureInfo.InvariantCulture, $"{e.Key} {e.Value} {e.Limit}\n"))))),
    ];

    private static HookOverEntry? Entry(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || Text(entry, "session") is not { } session || Text(entry, "hook") is not { } hook || Text(entry, "key") is not { } key || Time(entry, "since") is not { } since)
        {
            return null;
        }

        return new HookOverEntry(session, hook, key, Number(entry, "value"), Number(entry, "limit"), entry.TryGetProperty("flag", out var flag) && flag.ValueKind == JsonValueKind.True, since);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static long Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : 0;

    private static DateTimeOffset? Time(JsonElement element, string name) =>
        Text(element, name) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;
}
