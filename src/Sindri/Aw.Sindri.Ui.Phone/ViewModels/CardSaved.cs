using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A card's priority, due date and labels as chips, to read. They are what the desktop saved, so every one is somebody's own text.</summary>
internal static class CardSaved
{
    // why: the desktop shows three; more, or longer ones, would push the reply box off the closed phone
    private const int Labels = 3;
    private const int Longest = 30;

    /// <summary>The chips of one card. A done card has no colour that asks for anything, and no date of it is overdue.</summary>
    /// <param name="card">The card.</param>
    /// <param name="today">The day on this phone.</param>
    /// <param name="done">True in a done column.</param>
    /// <returns>The priority, the due date, then the labels; none that was not saved.</returns>
    internal static List<PhoneChip> Of(BoardCardRowView card, DateOnly today, bool done)
    {
        List<PhoneChip> chips = [];
        if (BoardText.Clean(card.Priority) is { Length: > 0 } priority && !string.Equals(priority, "None", StringComparison.OrdinalIgnoreCase))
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

    private static PhoneChip PriorityOf(string priority, bool done)
    {
        var tone = priority.ToUpperInvariant() switch
        {
            _ when done => PhoneTone.Neutral,
            "URGENT" => PhoneTone.Error,
            "HIGH" => PhoneTone.Warning,
            _ => PhoneTone.Neutral,
        };
        return new(Short(priority.ToLowerInvariant() + " priority"), tone);
    }

    // The words say it is overdue, so the colour is not the only sign. A date is what the computer saved: a day, or free words.
    private static PhoneChip DueOf(string due, DateOnly today, bool done)
    {
        var says = due.Contains("overdue", StringComparison.OrdinalIgnoreCase);
        var past = DateOnly.TryParseExact(due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day < today;
        var late = !done && (says || past || due.Contains("yesterday", StringComparison.OrdinalIgnoreCase));
        var words = says ? due : late ? "Overdue: " + due : "Due " + due;
        return new(Short(words), late ? PhoneTone.Error : PhoneTone.Neutral);
    }

    private static IEnumerable<PhoneChip> LabelsOf(string? saved)
    {
        var all = (saved ?? string.Empty).Split(',').Select(BoardText.Clean).Where(static l => l.Length > 0).ToList();
        foreach (var label in all.Take(Labels))
        {
            yield return new(Short(label), PhoneTone.Neutral);
        }

        if (all.Count > Labels)
        {
            yield return new(string.Create(CultureInfo.InvariantCulture, $"+{all.Count - Labels} more"), PhoneTone.Neutral);
        }
    }

    // by whole characters as a person sees them, so that no emoji is cut in half
    private static string Short(string text)
    {
        var seen = new StringInfo(text);
        return seen.LengthInTextElements <= Longest ? text : seen.SubstringByTextElements(0, Longest - 1) + "\u2026";
    }
}
