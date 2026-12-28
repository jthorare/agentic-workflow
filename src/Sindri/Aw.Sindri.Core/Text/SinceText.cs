using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Text;

/// <summary>The "since when" a command takes.</summary>
public static partial class SinceText
{
    /// <summary>'7d', a date (midnight UTC) or an RFC 3339 time.</summary>
    /// <param name="text">What was typed.</param>
    /// <param name="now">The instant days count back from.</param>
    /// <returns>The instant, or null for anything else.</returns>
    public static DateTimeOffset? Parse(string? text, DateTimeOffset now)
    {
        if (text is null)
        {
            return null;
        }

        if (Days.Match(text) is { Success: true } days)
        {
            var n = int.Parse(days.Groups["n"].Value, CultureInfo.InvariantCulture);
            return n >= 1 ? now.AddDays(-n) : null;
        }

        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }

        return text.Contains('T', StringComparison.Ordinal) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : null;
    }

    [GeneratedRegex("^(?<n>[0-9]{1,4})d\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Days { get; }
}
