using System.Globalization;

namespace Aw.Kernel.Dates;

/// <summary>The one due-word parser (todo spec D7): the quick-add box and the CLI read a trailing word, with the machine's local date passed in.</summary>
public static class DueWords
{
    private const string Hint = "Use today, tomorrow, mon..sun, next fri, Dec 5, MM-dd or yyyy-MM-dd.";

    private static readonly Dictionary<string, int> _months = new(StringComparer.Ordinal)
    {
        ["jan"] = 1,
        ["january"] = 1,
        ["feb"] = 2,
        ["february"] = 2,
        ["mar"] = 3,
        ["march"] = 3,
        ["apr"] = 4,
        ["april"] = 4,
        ["may"] = 5,
        ["jun"] = 6,
        ["june"] = 6,
        ["jul"] = 7,
        ["july"] = 7,
        ["aug"] = 8,
        ["august"] = 8,
        ["sep"] = 9,
        ["sept"] = 9,
        ["september"] = 9,
        ["oct"] = 10,
        ["october"] = 10,
        ["nov"] = 11,
        ["november"] = 11,
        ["dec"] = 12,
        ["december"] = 12,
    };

    /// <summary>Takes a trailing due word or two-word date off <paramref name="typed"/>: 'today', 'tomorrow', a weekday, short or long ('mon', 'thurs', 'friday', 'next fri'; the next one, never today), '&lt;month&gt; &lt;day&gt;' ('Dec 5'), 'MM-dd' (the next one, so next year once passed) or 'yyyy-MM-dd'. A trailing quote mark keeps the word as text.</summary>
    /// <param name="typed">The typed text.</param>
    /// <param name="today">The local date today.</param>
    /// <returns>The text and the date, or SND-TODO-003 for a word that looks like a date and isn't one.</returns>
    public static Result<DueSplit> Split(string typed, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var text = typed.Trim();
        if (text.EndsWith('"'))
        {
            return new DueSplit(text[..^1].TrimEnd(), Due: null);
        }

        var cut = text.LastIndexOfAny([' ', '\t']);
        if (cut < 0)
        {
            return new DueSplit(text, Due: null);
        }

        var rest = text[..cut].TrimEnd();
        if (SplitTwoWords(text, rest, today) is { } twoWord)
        {
            return twoWord;
        }

        var word = text[(cut + 1)..];
        var read = Resolve(word, today);
        if (read.IsSuccess)
        {
            return new DueSplit(rest, read.Value);
        }

        return LooksLikeDate(word) ? read.Error : new DueSplit(text, Due: null);
    }

    private static DueSplit? SplitTwoWords(string text, string rest, DateOnly today)
    {
        var cut2 = rest.LastIndexOfAny([' ', '\t']);
        if (cut2 < 0)
        {
            return Resolve(text, today).IsSuccess ? new DueSplit(text, Due: null) : null;
        }

        var read = Resolve(text[(cut2 + 1)..], today);
        return read.IsSuccess ? new DueSplit(text[..cut2].TrimEnd(), read.Value) : null;
    }

    /// <summary>Reads one due word, as '--due' takes it.</summary>
    /// <param name="word">The word.</param>
    /// <param name="today">The local date today.</param>
    /// <returns>The date, or SND-TODO-003.</returns>
    public static Result<DateOnly> Resolve(string word, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(word);
        var w = word.Trim().ToLowerInvariant();
        var read = Relative(w, today) ?? MonthNameDay(w, today) ?? MonthDay(w, today) ?? Written(w);
        return read is { } date ? date : DueErrors.BadDue.With($"'{word}' isn't a date. {Hint}");
    }

    private static DateOnly? Relative(string w, DateOnly today)
    {
        if (string.Equals(w, "today", StringComparison.Ordinal))
        {
            return today;
        }

        if (string.Equals(w, "tomorrow", StringComparison.Ordinal))
        {
            return today.AddDays(1);
        }

        var dayWord = w.StartsWith("next ", StringComparison.Ordinal) ? w[5..].TrimStart() : w;
        if (Weekday(dayWord) is not { } target)
        {
            return null;
        }

        var ahead = ((int)target - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(ahead == 0 ? 7 : ahead);
    }

    private static DateOnly? MonthNameDay(string w, DateOnly today)
    {
        var cut = w.IndexOf(' ', StringComparison.Ordinal);
        if (cut < 0)
        {
            return null;
        }

        var dayText = w[(cut + 1)..].TrimStart();
        if (!_months.TryGetValue(w[..cut], out var month) || dayText.Length is < 1 or > 2 || !IsDigits(dayText, 0, dayText.Length))
        {
            return null;
        }

        return NextMonthDay(month, Number(dayText, 0, dayText.Length), today);
    }

    private static DateOnly? MonthDay(string w, DateOnly today) =>
        w.Length == 5 && w[2] == '-' && IsDigits(w, 0, 2) && IsDigits(w, 3, 2)
            ? NextMonthDay(Number(w, 0, 2), Number(w, 3, 2), today)
            : null;

    private static DateOnly? NextMonthDay(int month, int day, DateOnly today)
    {
        for (var year = today.Year; year <= today.Year + 8; year++)
        {
            if (Exists(year, month, day) && new DateOnly(year, month, day) >= today)
            {
                return new DateOnly(year, month, day);
            }
        }

        return null;
    }

    private static bool Exists(int year, int month, int day) => month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month);

    private static DateOnly? Written(string w) =>
        w.Length == 10 && DateOnly.TryParseExact(w, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var written) ? written : null;

    private static bool LooksLikeDate(string word) =>
        (word.Length == 5 && IsDigits(word, 0, 2) && word[2] == '-' && IsDigits(word, 3, 2))
        || (word.Length == 10 && IsDigits(word, 0, 4) && word[4] == '-' && IsDigits(word, 5, 2) && word[7] == '-' && IsDigits(word, 8, 2));

    private static bool IsDigits(string s, int start, int count)
    {
        for (var i = start; i < start + count; i++)
        {
            if (i >= s.Length || s[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static int Number(string s, int start, int count) => int.Parse(s.AsSpan(start, count), NumberStyles.None, CultureInfo.InvariantCulture);

    private static DayOfWeek? Weekday(string w) => w switch
    {
        "mon" or "monday" => DayOfWeek.Monday,
        "tue" or "tues" or "tuesday" => DayOfWeek.Tuesday,
        "wed" or "weds" or "wednesday" => DayOfWeek.Wednesday,
        "thu" or "thur" or "thurs" or "thursday" => DayOfWeek.Thursday,
        "fri" or "friday" => DayOfWeek.Friday,
        "sat" or "saturday" => DayOfWeek.Saturday,
        "sun" or "sunday" => DayOfWeek.Sunday,
        _ => null,
    };
}
