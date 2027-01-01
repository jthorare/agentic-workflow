using System.Globalization;

namespace Aw.Hooks.Core.Model;

/// <summary>
/// Frozen advisory hook list and call-tag grammar matching 'config/lib/hook-cost.sh' and 'config/policy/hook-budgets.json'.
/// </summary>
public static class HookBudgetPolicy
{
    private static readonly HashSet<string> _advisory = new(StringComparer.Ordinal)
    {
        "judge-health",
        "sindri-nudge",
        "sindri-tasks",
    };

    /// <summary>Returns true only for hooks allowed to be skipped when over session budget.</summary>
    /// <param name="hookName">Hook name (with or without leading 'aw:').</param>
    /// <returns>True when the hook is on the frozen advisory list.</returns>
    public static bool IsAdvisory(string? hookName)
    {
        if (string.IsNullOrEmpty(hookName))
        {
            return false;
        }

        var normalized = hookName.StartsWith("aw:", StringComparison.Ordinal) ? hookName[3..] : hookName;
        return _advisory.Contains(normalized);
    }

    /// <summary>Validates a call tag against '^[A-Za-z0-9._-]{1,128}:[1-9][0-9]{0,9}:[0-9]{1,20}(\.[0-9]{1,9})?$'.</summary>
    /// <param name="callTag">Candidate call tag.</param>
    /// <returns>True when valid.</returns>
    public static bool IsValidCallTag(string? callTag)
    {
        if (string.IsNullOrEmpty(callTag))
        {
            return false;
        }

        var firstColon = callTag.IndexOf(':', StringComparison.Ordinal);
        if (firstColon is <= 0 or > 128)
        {
            return false;
        }

        var secondColon = callTag.IndexOf(':', firstColon + 1);
        if (secondColon <= firstColon + 1 || secondColon >= callTag.Length - 1)
        {
            return false;
        }

        var sidPart = callTag.AsSpan(0, firstColon);
        var pidPart = callTag.AsSpan(firstColon + 1, secondColon - firstColon - 1);
        var tsPart = callTag.AsSpan(secondColon + 1);
        return IsSidChars(sidPart) && IsPidPart(pidPart) && IsTimestampPart(tsPart);
    }

    /// <summary>Formats an 'AW_HOOK_CALL' tag from session name, process ID, and Unix epoch timestamp.</summary>
    /// <param name="sessionName">Validated session ID or '_nosid'.</param>
    /// <param name="processId">Positive process ID.</param>
    /// <param name="utcNow">Current UTC time.</param>
    /// <returns>Formatted call tag.</returns>
    public static string FormatCallTag(string sessionName, int processId, DateTimeOffset utcNow)
    {
        var unixTicks = utcNow.ToUnixTimeMilliseconds();
        var secs = unixTicks / 1000;
        var micros = utcNow.Ticks % TimeSpan.TicksPerSecond / 10;
        return string.Create(CultureInfo.InvariantCulture, $"{sessionName}:{Math.Max(1, processId)}:{secs}.{micros:D6}");
    }

    private static bool IsSidChars(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPidPart(ReadOnlySpan<char> span)
    {
        if (span.Length is < 1 or > 10 || span[0] is < '1' or > '9')
        {
            return false;
        }

        for (var i = 1; i < span.Length; i++)
        {
            if (!char.IsAsciiDigit(span[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTimestampPart(ReadOnlySpan<char> span)
    {
        var dot = span.IndexOf('.');
        if (dot < 0)
        {
            return IsDigits(span, 1, 20);
        }

        return IsDigits(span[..dot], 1, 20) && IsDigits(span[(dot + 1)..], 1, 9);
    }

    private static bool IsDigits(ReadOnlySpan<char> span, int min, int max)
    {
        if (span.Length < min || span.Length > max)
        {
            return false;
        }

        foreach (var c in span)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
