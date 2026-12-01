using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Home;

/// <summary>The snooze picker's time rules (home spec §5.3): the four presets and the typed text, worked out in the owner's local zone.</summary>
public static class HomeSnoozeWhen
{
    /// <summary>The longest snooze in days (spec §5.3, code SND-HOME-008).</summary>
    public const int MaxDays = 365;

    private static readonly TimeOnly _defaultTime = new(9, 0);
    private static readonly TimeOnly _laterToday = new(17, 0);
    private static readonly string[] _daySuffixes = ["", "st", "nd", "rd", "th"];
    private static readonly TimeSpan _laterTodayCutoff = TimeSpan.FromHours(14);

    /// <summary>Reads typed text such as <c lang="text">fri 14:00</c>, <c lang="text">nov 20</c> or <c lang="text">in 2h</c>.</summary>
    /// <param name="text">What the owner typed.</param>
    /// <param name="clock">The clock; its local zone is the owner's zone.</param>
    /// <returns>The instant, SND-HOME-007 when the text can't be read, or SND-HOME-008 when the time is past or over 365 days away.</returns>
    public static Result<DateTimeOffset> Parse(string text, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(clock);
        var local = new LocalClock(clock.GetLocalNow(), clock.LocalTimeZone);
        var tokens = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Resolve(tokens, local) is { } at ? Bound(at, local.Now) : Unreadable(text);
    }

    /// <summary>Works out a preset: <c lang="text">later-today</c>, <c lang="text">tomorrow</c>, <c lang="text">monday</c> or <c lang="text">next-week</c>.</summary>
    /// <param name="key">The preset key.</param>
    /// <param name="clock">The clock; its local zone is the owner's zone.</param>
    /// <returns>The instant, or SND-HOME-007 for an unknown key.</returns>
    public static Result<DateTimeOffset> Preset(string key, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(clock);
        var local = new LocalClock(clock.GetLocalNow(), clock.LocalTimeZone);
        var at = key.Trim().ToLowerInvariant() switch
        {
            "later-today" => local.Now.TimeOfDay > _laterTodayCutoff ? local.Now.AddHours(3) : local.At(local.Today, _laterToday),
            "tomorrow" => local.At(local.Today.AddDays(1), _defaultTime),
            "monday" => local.At(local.Today.AddDays(DaysUntil(DayOfWeek.Monday, local.Today.DayOfWeek, allowToday: false)), _defaultTime),
            "next-week" => local.At(local.Today.AddDays(7), _defaultTime),
            _ => (DateTimeOffset?)null,
        };
        return at is { } instant ? Bound(instant, local.Now) : Unreadable(key);
    }

    private static Result<DateTimeOffset> Bound(DateTimeOffset at, DateTimeOffset now) =>
        at <= now || at > now.AddDays(MaxDays)
            ? SindriErrors.HomeSnoozeOutOfRange.With($"A snooze must end after now and within {MaxDays.ToString(CultureInfo.InvariantCulture)} days.")
            : at;

    private static Error Unreadable(string text) =>
        SindriErrors.HomeSnoozeUnreadable.With($"Can't read '{text}' as a time. Try 'fri 14:00', 'nov 20' or 'in 2h'.");

    private static DateTimeOffset? Resolve(string[] tokens, LocalClock local)
    {
        if (tokens.Length == 0)
        {
            return null;
        }

        if (string.Equals(tokens[0], "in", StringComparison.Ordinal))
        {
            return Relative(string.Concat(tokens.Skip(1)), local);
        }

        var time = ReadTime(tokens[^1]);
        var dateTokens = time is null ? tokens : tokens[..^1];
        return dateTokens.Length == 0 ? NextTime(time, local) : OnDate(dateTokens, time ?? _defaultTime, local);
    }

    private static DateTimeOffset? NextTime(TimeOnly? time, LocalClock local)
    {
        if (time is not { } at)
        {
            return null;
        }

        var today = local.At(local.Today, at);
        return today > local.Now ? today : local.At(local.Today.AddDays(1), at);
    }

    private static DateTimeOffset? OnDate(string[] tokens, TimeOnly time, LocalClock local)
    {
        if (tokens.Length == 1)
        {
            return OnOneWord(tokens[0], time, local);
        }

        return tokens.Length == 2 ? OnMonthDay(tokens, time, local) : null;
    }

    private static DateTimeOffset? OnOneWord(string word, TimeOnly time, LocalClock local)
    {
        return word switch
        {
            "today" => local.At(local.Today, time),
            "tomorrow" => local.At(local.Today.AddDays(1), time),
            _ => OnWeekday(word, time, local),
        };
    }

    private static DateTimeOffset? OnWeekday(string word, TimeOnly time, LocalClock local)
    {
        if (NameIndex(CultureInfo.InvariantCulture.DateTimeFormat.DayNames, word) is not { } day)
        {
            return null;
        }

        var ahead = DaysUntil((DayOfWeek)day, local.Today.DayOfWeek, allowToday: true);
        var at = local.At(local.Today.AddDays(ahead), time);
        return at > local.Now ? at : local.At(local.Today.AddDays(ahead + 7), time);
    }

    private static DateTimeOffset? OnMonthDay(string[] tokens, TimeOnly time, LocalClock local)
    {
        var (monthWord, dayWord) = ReadDay(tokens[0]) is null ? (tokens[0], tokens[1]) : (tokens[1], tokens[0]);
        if (NameIndex(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames, monthWord) is not { } zeroBased || ReadDay(dayWord) is not { } dayOfMonth)
        {
            return null;
        }

        var month = zeroBased + 1;
        var year = local.Today.Year;
        return InMonth(year, month, dayOfMonth, time, local) is { } thisYear && thisYear > local.Now
            ? thisYear
            : InMonth(year + 1, month, dayOfMonth, time, local);
    }

    private static DateTimeOffset? InMonth(int year, int month, int day, TimeOnly time, LocalClock local) =>
        day >= 1 && day <= DateTime.DaysInMonth(year, month) ? local.At(new DateOnly(year, month, day), time) : null;

    private static DateTimeOffset? Relative(string text, LocalClock local)
    {
        var digits = text.TakeWhile(char.IsAsciiDigit).Count();
        if (digits == 0 || !int.TryParse(text.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out var amount) || amount > 100_000)
        {
            return null;
        }

        return text[digits..] switch
        {
            "m" or "min" or "mins" or "minute" or "minutes" => local.Now.AddMinutes(amount),
            "h" or "hr" or "hrs" or "hour" or "hours" => local.Now.AddHours(amount),
            "d" or "day" or "days" => local.At(local.Today.AddDays(amount), TimeOnly.FromDateTime(local.Now.DateTime)),
            "w" or "week" or "weeks" => local.At(local.Today.AddDays(amount * 7), TimeOnly.FromDateTime(local.Now.DateTime)),
            _ => null,
        };
    }

    private static TimeOnly? ReadTime(string token)
    {
        var meridiem = MeridiemOffset(token);
        var body = meridiem < 0 ? token : token[..^2];
        if (meridiem < 0 && !body.Contains(':', StringComparison.Ordinal))
        {
            return null;
        }

        return ReadClock(body, meridiem);
    }

    private static TimeOnly? ReadClock(string body, int meridiem)
    {
        var parts = body.Split(':');
        if (parts.Length > 2 || !TryNumber(parts[0], out var hour) || !TryMinute(parts, out var minute))
        {
            return null;
        }

        if (meridiem >= 0)
        {
            hour = hour is >= 1 and <= 12 ? (hour % 12) + meridiem : -1;
        }

        return hour is >= 0 and <= 23 && minute is >= 0 and <= 59 ? new TimeOnly(hour, minute) : null;
    }

    private static int MeridiemOffset(string token)
    {
        if (token.EndsWith("pm", StringComparison.Ordinal))
        {
            return 12;
        }

        return token.EndsWith("am", StringComparison.Ordinal) ? 0 : -1;
    }

    private static bool TryMinute(string[] parts, out int minute)
    {
        minute = 0;
        return parts.Length == 1 || TryNumber(parts[1], out minute);
    }

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static int? ReadDay(string token)
    {
        var digits = token.TakeWhile(char.IsAsciiDigit).Count();
        var suffix = token[digits..];
        var known = _daySuffixes.Contains(suffix, StringComparer.Ordinal);
        return digits > 0 && known && TryNumber(token[..digits], out var day) ? day : null;
    }

    private static int? NameIndex(string[] names, string word)
    {
        if (word.Length < 3)
        {
            return null;
        }

        var index = Array.FindIndex(names, n => n.StartsWith(word, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? null : index;
    }

    private static int DaysUntil(DayOfWeek target, DayOfWeek today, bool allowToday)
    {
        var ahead = ((int)target - (int)today + 7) % 7;
        return ahead == 0 && !allowToday ? 7 : ahead;
    }

    private readonly record struct LocalClock(DateTimeOffset Now, TimeZoneInfo Zone)
    {
        public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

        public DateTimeOffset At(DateOnly day, TimeOnly time)
        {
            var wall = day.ToDateTime(time, DateTimeKind.Unspecified);
            if (Zone.IsInvalidTime(wall))
            {
                wall = wall.AddHours(1);
            }

            return new DateTimeOffset(wall, Zone.GetUtcOffset(wall));
        }
    }
}
