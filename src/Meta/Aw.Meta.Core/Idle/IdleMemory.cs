using System.Globalization;

namespace Aw.Meta.Core.Idle;

/// <summary>Each lane's idle clock, kept between watches so a re-armed one neither repeats a report nor restarts a clock.</summary>
/// <param name="Entries">The clocks by lane.</param>
internal sealed record IdleMemory(IReadOnlyDictionary<string, IdleEntry> Entries)
{
    private const char Separator = '\t';
    private const string None = "-";

    /// <summary>No clock running.</summary>
    internal static IdleMemory Empty { get; } = new(new Dictionary<string, IdleEntry>(StringComparer.OrdinalIgnoreCase));

    /// <summary>Reads the stored text.</summary>
    /// <param name="text">What <see cref="Format"/> wrote; null or damaged lines read as no clock.</param>
    /// <returns>The memory.</returns>
    internal static IdleMemory Parse(string? text)
    {
        var entries = new Dictionary<string, IdleEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ParseLine(line) is var (lane, entry))
            {
                entries[lane] = entry;
            }
        }

        return new IdleMemory(entries);
    }

    /// <summary>Writes the memory as text.</summary>
    /// <returns>One line per lane, in lane order.</returns>
    internal string Format() =>
        string.Join('\n', Entries.OrderBy(static e => e.Key, StringComparer.Ordinal).Select(static e => string.Join(
            Separator,
            e.Key,
            Time(e.Value.Since),
            Time(e.Value.Mark),
            e.Value.Activity is { } activity ? Time(activity) : None,
            Flag(e.Value.Pending),
            e.Value.Count.ToString(CultureInfo.InvariantCulture),
            Flag(e.Value.Reported),
            Flag(e.Value.Unseen))));

    private static (string Lane, IdleEntry Entry)? ParseLine(string line)
    {
        var parts = line.Split(Separator);
        if (parts.Length != 8 || parts[0].Length == 0 || Read(parts[1]) is not { } since || Read(parts[2]) is not { } mark
            || !int.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            return null;
        }

        var activity = string.Equals(parts[3], None, StringComparison.Ordinal) ? null : Read(parts[3]);
        return activity is null && !string.Equals(parts[3], None, StringComparison.Ordinal)
            ? null
            : (parts[0], new IdleEntry(since, mark, activity, IsSet(parts[4]), count, IsSet(parts[6]), IsSet(parts[7])));
    }

    private static string Time(DateTimeOffset at) => at.ToString("O", CultureInfo.InvariantCulture);

    private static string Flag(bool value) => value ? "1" : "0";

    private static bool IsSet(string text) => string.Equals(text, "1", StringComparison.Ordinal);

    private static DateTimeOffset? Read(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;
}
