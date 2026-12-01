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
            var marks = root.TryGetProperty("sessions", out var sessions) && sessions.ValueKind == JsonValueKind.Array ? sessions.EnumerateArray().Select(Mark).OfType<HookSessionMark>().ToList() : [];
            return new HookBudgetState(Time(root, "checkedAt"), entries) { Sessions = marks, Budgets = Text(root, "budgets") };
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

            WriteEntries(writer, state.Over);
            if (state.Budgets is { } budgets)
            {
                writer.WriteString("budgets", budgets);
            }

            WriteMarks(writer, state.Sessions);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    private static void WriteEntries(Utf8JsonWriter writer, IReadOnlyList<HookOverEntry> over)
    {
        writer.WriteStartArray("over");
        foreach (var entry in over)
        {
            writer.WriteStartObject();
            writer.WriteString("session", entry.Session);
            writer.WriteString("hook", entry.Hook);
            writer.WriteString("key", entry.Key);
            writer.WriteNumber("value", entry.Value);
            writer.WriteNumber("limit", entry.Limit);
            writer.WriteBoolean("flag", entry.Flag);
            writer.WriteString("since", entry.Since.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteBoolean("skipped", entry.Skipped);
            if (entry.FlagHeldBy is { } heldBy)
            {
                writer.WriteString("flagHeldBy", heldBy);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteMarks(Utf8JsonWriter writer, IReadOnlyList<HookSessionMark> marks)
    {
        writer.WriteStartArray("sessions");
        foreach (var mark in marks)
        {
            writer.WriteStartObject();
            writer.WriteString("session", mark.Session);
            writer.WriteNumber("size", mark.Size);
            writer.WriteString("modified", mark.Modified.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteStartArray("hooks");
            foreach (var hook in mark.Hooks)
            {
                writer.WriteStringValue(hook);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>The first line of a flag whose hook the wrapper skips while the flag exists (config/lib/hook-cost.sh reads it).</summary>
    internal const string SkipLine = "enforce skip\n";

    /// <summary>
    /// One flag per session and hook with a flagged entry; its text is one "key value limit" line per budget, after the skip line when
    /// the hook's entries say it is skipped in that session.
    /// </summary>
    internal static IReadOnlyList<HookOverFlag> Flags(IReadOnlyList<HookOverEntry> over) =>
    [
        .. over
            .Where(static e => e.Flag)
            .GroupBy(static e => (e.Session, e.Hook))
            .Select(g => new HookOverFlag(g.Key.Session, g.Key.Hook, (g.Any(static e => e.Skipped) ? SkipLine : string.Empty) + string.Concat(g.Select(static e => string.Create(CultureInfo.InvariantCulture, $"{e.Key} {e.Value} {e.Limit}\n"))))),
    ];

    private static HookOverEntry? Entry(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || Text(entry, "session") is not { } session || Text(entry, "hook") is not { } hook || Text(entry, "key") is not { } key || Time(entry, "since") is not { } since)
        {
            return null;
        }

        return new HookOverEntry(session, hook, key, Number(entry, "value"), Number(entry, "limit"), entry.TryGetProperty("flag", out var flag) && flag.ValueKind == JsonValueKind.True, since)
        {
            Skipped = entry.TryGetProperty("skipped", out var skipped) && skipped.ValueKind == JsonValueKind.True,
            FlagHeldBy = Text(entry, "flagHeldBy"),
        };
    }

    private static HookSessionMark? Mark(JsonElement mark)
    {
        if (mark.ValueKind != JsonValueKind.Object || Text(mark, "session") is not { } session || Time(mark, "modified") is not { } modified || !mark.TryGetProperty("hooks", out var hooks) || hooks.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return new HookSessionMark(session, Number(mark, "size"), modified, [.. hooks.EnumerateArray().Where(static h => h.ValueKind == JsonValueKind.String).Select(static h => h.GetString() ?? string.Empty)]);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static long Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : 0;

    private static DateTimeOffset? Time(JsonElement element, string name) =>
        Text(element, name) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;
}
