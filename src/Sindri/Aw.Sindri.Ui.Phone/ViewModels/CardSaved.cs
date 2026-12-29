using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;
using DesktopWords = Aw.Sindri.Ui.ViewModels.Labels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A card's hands-off mark, priority, due date and labels as chips, to read. All but the mark are what the desktop saved, so they are somebody's own text.</summary>
internal static class CardSaved
{
    // why: the desktop shows three; more, or longer ones, would push the reply box off the closed phone
    private const int Labels = 3;
    private const int Longest = 30;

    /// <summary>The chips of one card. A done card has no colour that asks for anything, and no date of it is overdue.</summary>
    /// <param name="card">The card.</param>
    /// <param name="today">The day on this phone.</param>
    /// <param name="done">True in a done column.</param>
    /// <returns>Hands-off, the priority, the due date, then the labels; none that was not saved.</returns>
    internal static List<PhoneChip> Of(BoardCardRowView card, DateOnly today, bool done)
    {
        List<PhoneChip> chips = [];
        if (card.HandsOff)
        {
            chips.Add(new(DesktopWords.BoardHandsOffTag, done ? PhoneTone.Neutral : PhoneTone.Warning) { InRow = !done });
        }

        if (BoardText.Clean(card.Priority) is { Length: > 0 } priority && !IsNone(priority))
        {
            chips.Add(PriorityOf(priority, done));
        }

        if (BoardText.Clean(card.Due) is { Length: > 0 } due)
        {
            chips.Add(DueOf(due, today, done));
        }

        chips.AddRange(LabelsOf(card.Labels));
        return chips;
    }

    /// <summary>What VoiceOver says of the subtask line: "2 of 5 done" can stand right above "Step 3 of 6", so it names the subtasks.</summary>
    /// <param name="card">The card as the board gives it.</param>
    /// <returns>The words, or null when the card has no such line.</returns>
    internal static string? Spoken(BoardCardView card)
    {
        var count = card.Subtasks is { Total: > 0 } subtasks ? string.Create(CultureInfo.InvariantCulture, $"{subtasks.Done} of {subtasks.Total} subtasks done") : null;
        var parent = BoardText.Clean(card.PartOf) is { Length: > 0 } key ? (count is null ? "Part of " : "part of ") + key : null;
        return string.Join(", ", new[] { count, parent }.OfType<string>()) is { Length: > 0 } said ? said : null;
    }

    // "None", "No priority" and "priority: none" all say there is none
    private static bool IsNone(string priority) => LevelOf(priority.ToLowerInvariant()) is "none" or "no";

    // why: "priority: high" and "high-priority" say "high" too, while "not high" and "highway" don't
    private static string LevelOf(string words) => string.Join(' ', words.Replace(':', ' ').Replace('-', ' ')
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(static w => !string.Equals(w, "priority", StringComparison.Ordinal)));

    private static PhoneChip PriorityOf(string priority, bool done)
    {
        var words = priority.ToLowerInvariant();
        var tone = LevelOf(words) switch
        {
            _ when done => PhoneTone.Neutral,
            "urgent" => PhoneTone.Error,
            "high" => PhoneTone.Warning,
            _ => PhoneTone.Neutral,
        };
        return new(Short(words.Contains("priority", StringComparison.Ordinal) ? words : words + " priority"), tone);
    }

    // The words say it is overdue, so the colour is not the only sign. A date is what the computer saved: a day, or free words.
    private static PhoneChip DueOf(string due, DateOnly today, bool done)
    {
        var says = due.Contains("overdue", StringComparison.OrdinalIgnoreCase);
        var bare = WithoutDue(due);
        var past = DateOnly.TryParseExact(bare, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day < today;
        var late = !done && (says || past || due.Contains("yesterday", StringComparison.OrdinalIgnoreCase));
        var words = says ? due : late ? "Overdue: " + bare : bare.Length < due.Length ? due : "Due " + due;
        return new(Short(words), late ? PhoneTone.Error : PhoneTone.Neutral) { InRow = late };
    }

    // "due yesterday" is "yesterday" behind "Overdue: ", so no word comes twice
    private static string WithoutDue(string due) =>
        string.Equals(due.Split(' ', ':')[0], "due", StringComparison.OrdinalIgnoreCase) ? due[3..].TrimStart(' ', ':') : due;

    private static IEnumerable<PhoneChip> LabelsOf(string? saved)
    {
        var all = (saved ?? string.Empty).Split(',').Select(BoardText.Clean).Where(static l => l.Length > 0).ToList();
        foreach (var label in all.Take(Labels))
        {
            yield return new(Short(label), PhoneTone.Neutral) { InRow = false };
        }

        if (all.Count > Labels)
        {
            yield return new(string.Create(CultureInfo.InvariantCulture, $"+{all.Count - Labels} more"), PhoneTone.Neutral) { InRow = false };
        }
    }

    // by whole characters as a person sees them, so that no emoji is cut in half
    private static string Short(string text)
    {
        var seen = new StringInfo(text);
        return seen.LengthInTextElements <= Longest ? text : seen.SubstringByTextElements(0, Longest - 1) + "\u2026";
    }
}
