using System.Text;
using System.Text.Json;

namespace Aw.Meta.Core.HookCosts;

/// <summary>Reads a session file's text into records. A line it can't use is left out and counted, never guessed at.</summary>
public static class HookCostLines
{
    /// <summary>The longest line read, in bytes. A record is about 150 bytes.</summary>
    public const int MaxLineBytes = 4096;

    private const int Version = 1;
    private const int MaxNameLength = 64;

    // The last second of the year 9999, the last one a DateTimeOffset holds. A ts outside 0..this comes from a broken writer.
    private const long MaxUnixSeconds = 253_402_300_799;

    /// <summary>Parses the text of one session file.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The records in file order, and the count of lines left out: a last line with no line end, a line over 4 KiB, a line that is not a version 1 record (a ts that is no date makes it one).</returns>
    public static HookCostBatch Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var records = new List<HookCostRecord>();
        var (cutOff, oversize, invalid) = (0, 0, 0);
        var start = 0;
        while (start < text.Length)
        {
            var end = text.IndexOf('\n', start);
            var line = text.AsMemory(start, (end < 0 ? text.Length : end) - start);
            start = end < 0 ? text.Length : end + 1;
            if (line.Span.IsWhiteSpace())
            {
                continue;
            }

            if (end < 0)
            {
                cutOff++;
            }
            else if (Encoding.UTF8.GetByteCount(line.Span) > MaxLineBytes)
            {
                oversize++;
            }
            else if (Record(line) is { } record)
            {
                records.Add(record);
            }
            else
            {
                invalid++;
            }
        }

        return new HookCostBatch(records, new HookCostSkips(cutOff, oversize, invalid));
    }

    private static HookCostRecord? Record(ReadOnlyMemory<char> line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Number(root, "v") != Version || Name(root, "hook") is not { } hook || Name(root, "provider") is not { } provider)
            {
                return null;
            }

            var rc = Number(root, "rc");
            if (!Stamped(root, out var ts, out var wd))
            {
                return null;
            }

            return new HookCostRecord(provider, hook, ts, rc is >= int.MinValue and <= int.MaxValue ? (int)rc : null, Number(root, "us") is >= 0 and var us ? us : null, Number(root, "out") ?? 0, Number(root, "err") ?? 0) { BudgetSkip = Number(root, "skip") == 1, WatchdogKill = wd == 1 };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A hook or provider name: the record contract's characters only, so a name is safe in a flag file's name.
    private static string? Name(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= MaxNameLength } name
        && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-')
            ? name
            : null;

    // A ts that is absent or null is a record with no time. Any other ts must be a whole number from 0 to the last date a
    // DateTimeOffset holds. A "wd" that is absent or null is no kill, as is 0; 1 is a kill. Anything else is a broken line.
    private static bool Stamped(JsonElement root, out long? ts, out long? wd)
    {
        wd = null;
        return Whole(root, "ts", out ts) && (ts is null || (ts >= 0 && ts <= MaxUnixSeconds)) && Whole(root, "wd", out wd) && (wd is null or 0 or 1);
    }

    // False when the property is there and is not a whole number in a long's range. A null ts or wd counts as absent.
    private static bool Whole(JsonElement root, string property, out long? number)
    {
        number = null;
        if (!root.TryGetProperty(property, out var value) || (value.ValueKind == JsonValueKind.Null && (string.Equals(property, "ts", StringComparison.Ordinal) || string.Equals(property, "wd", StringComparison.Ordinal))))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var whole))
        {
            return false;
        }

        number = whole;
        return true;
    }

    private static long? Number(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;
}
