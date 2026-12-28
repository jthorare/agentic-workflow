using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the line about agents that ended together (issue 7063).</summary>
internal static partial class Labels
{
    internal const string EndedTogetherDismiss = "Not now";
    internal const string EndedTogetherHide = "Hide";
    internal const string EndedTogetherNobody = "Nothing was started. These agents were asked before, or their cards changed.";

    private static KeyValuePair<string, string>[] EndedTogetherActions() => [new("BringAgentsBack", "Bring the agents back")];

    /// <summary>What happened, who comes back, how far that is, and why the others stay.</summary>
    internal static string EndedTogether(EndedAgentsView view, DateTimeOffset at, DateTimeOffset now)
    {
        var time = at.ToString(at.Date == now.Date ? "HH:mm" : "MMM d, HH:mm", CultureInfo.InvariantCulture);
        var why = view.TerminalsClosed ? "because their terminals were closed" : "because their terminals were gone";
        string[] parts =
        [
            string.Create(CultureInfo.InvariantCulture, $"{view.Ended} agents ended at {time}, {why}."),
            EndedTogetherCan(view),
            EndedTogetherAsked(view),
            EndedTogetherFailed(view.Failed ?? []),
            view.Staying is { Count: > 0 } stay ? $"The others: {string.Join(", ", stay)}." : string.Empty,
        ];
        return string.Join(' ', parts.Where(static p => p.Length > 0));
    }

    internal static string BringBackAgents(int count) => string.Create(CultureInfo.InvariantCulture, $"Bring {count} back");

    private static string EndedTogetherCan(EndedAgentsView view) =>
        view.Cards is { Count: > 0 } cards && cards.Count < view.Ended ? string.Create(CultureInfo.InvariantCulture, $"{cards.Count} can come back.") : string.Empty;

    private static string EndedTogetherAsked(EndedAgentsView view)
    {
        var asked = view.Coming + view.Back + (view.Failed?.Count ?? 0);
        if (asked == 0)
        {
            return string.Empty;
        }

        var follow = view.Coming == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" {view.Coming} still to come, a few at a time.");
        return string.Create(CultureInfo.InvariantCulture, $"{view.Back} of {asked} are back.{follow}");
    }

    private static string EndedTogetherFailed(IReadOnlyList<string> titles)
    {
        if (titles.Count == 0)
        {
            return string.Empty;
        }

        return titles.Count == 1 ? $"\u201c{titles[0]}\u201d did not come back. Its card says why."
            : string.Create(CultureInfo.InvariantCulture, $"\u201c{titles[0]}\u201d and {titles.Count - 1} more did not come back. Their cards say why.");
    }
}
