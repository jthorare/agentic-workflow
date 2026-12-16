using System.Globalization;

namespace Aw.Meta.Core.Obligations;

/// <summary>A nudge the meta owes a lane the watch reported LANE IDLE for (#4913); any send to the lane after <paramref name="At"/> settles it.</summary>
/// <param name="Lane">The lane name.</param>
/// <param name="Session">The lane's session name ("team-lane"), the address a send to it carries.</param>
/// <param name="LaneSend">True for a lane on this box that does not run Claude Code: it is nudged with lane-send, not SendMessage.</param>
/// <param name="At">When the watch reported it idle.</param>
/// <param name="Minutes">How long it had been idle then.</param>
public sealed record IdleNudge(string Lane, string Session, bool LaneSend, DateTimeOffset At, int Minutes)
{
    private const char Separator = '\t';

    /// <summary>The canned nudge. A plain "are you working?" makes a lane re-ask the owner its parked question, so it says what to do instead.</summary>
    /// <param name="minutes">How long the lane has been idle.</param>
    /// <returns>The text.</returns>
    public static string Text(int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"You've been idle {minutes}m. If you're waiting on the owner: put the question in the owner queue, take the default you'd recommend, and keep going. Else pick the next item in your queue, or say exactly what blocks you.");

    /// <summary>Reads the stored nudges.</summary>
    /// <param name="text">What <see cref="Format"/> wrote; null or damaged lines read as none.</param>
    /// <returns>The nudges.</returns>
    public static IReadOnlyList<IdleNudge> Parse(string? text)
    {
        var nudges = new List<IdleNudge>();
        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(Separator);
            if (parts.Length == 5 && parts[0].Length > 0 && parts[1].Length > 0
                && DateTimeOffset.TryParse(parts[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                && int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
            {
                nudges.Add(new IdleNudge(parts[0], parts[1], string.Equals(parts[2], "lane-send", StringComparison.Ordinal), at, minutes));
            }
        }

        return nudges;
    }

    /// <summary>Writes nudges as text, one line each in lane order.</summary>
    /// <param name="nudges">The nudges.</param>
    /// <returns>The text.</returns>
    public static string Format(IEnumerable<IdleNudge> nudges) =>
        string.Join('\n', nudges.OrderBy(static n => n.Lane, StringComparer.Ordinal).Select(static n => string.Join(
            Separator,
            n.Lane,
            n.Session,
            n.LaneSend ? "lane-send" : "send-message",
            n.At.ToString("O", CultureInfo.InvariantCulture),
            n.Minutes.ToString(CultureInfo.InvariantCulture))));
}
