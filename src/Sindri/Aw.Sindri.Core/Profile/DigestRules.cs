using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>The checks of the 'digest:' block (issue 5255): the times read, and each quiet entry names one notify node of one workflow. They run while the digest is off too, so turning it on never meets an old typo.</summary>
internal static partial class DigestRules
{
    internal static Error? Check(DigestSettings? digest) => digest is null ? null : CheckSchedule(digest) ?? CheckQuiet(digest.Quiet);

    private static Error? CheckSchedule(DigestSettings digest)
    {
        // why: an absent timezone is the machine's, which is read when the digest runs; check an explicit id here without calling Digests (which depends on Graph -> Profile)
        if (digest.Timezone is { } timezone && !TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out _))
        {
            return Invalid("digest.timezone", $"'{timezone}' is not a known IANA id; use a name like America/Los_Angeles, or leave the key out for this machine's timezone");
        }

        if (digest.At is { } at && !TryTime(at, out _))
        {
            return Invalid("digest.at", $"'{at}' is not a time; write it as HH:mm, such as 09:00");
        }

        return digest.QuietHours is { } quietHours && !TrySpan(quietHours, out _)
            ? Invalid("digest.quietHours", $"'{quietHours}' is not a span; write it as HH:mm-HH:mm with two different times, such as 22:00-07:00")
            : null;
    }

    private static Error? CheckQuiet(IReadOnlyList<string>? quiet)
    {
        if (quiet is null)
        {
            return null;
        }

        for (var i = 0; i < quiet.Count; i++)
        {
            if (!IsQuietEntry(quiet[i]))
            {
                return Invalid(string.Create(CultureInfo.InvariantCulture, $"digest.quiet[{i}]"), $"'{quiet[i]}' is not '<workflow>/<notify node>', such as nightly/notify");
            }
        }

        return null;
    }

    internal static bool TryTime(string text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    internal static bool TrySpan(string text, out (TimeOnly Start, TimeOnly End) span)
    {
        span = default;
        var parts = text.Split('-');
        if (parts.Length != 2 || !TryTime(parts[0], out var start) || !TryTime(parts[1], out var end) || start == end)
        {
            return false;
        }

        span = (start, end);
        return true;
    }

    // Matches WorkflowSlug ('^[a-z0-9][a-z0-9-]{0,62}$') '/' NodeId ('^[a-z][a-z0-9_]{0,63}$') without taking a dependency on Graph.Ids.
    internal static bool IsQuietEntry(string? entry) => entry is not null && QuietEntryShape.IsMatch(entry);

    private static Error Invalid(string keyPath, string problem) => SindriErrors.ProfileInvalid.With($"{keyPath}: {problem}");

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}/[a-z][a-z0-9_]{0,63}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex QuietEntryShape { get; }
}
