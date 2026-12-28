using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the line about agents that ended together (issue 7063).</summary>
internal static partial class Labels
{
    internal const string EndedTogetherDismiss = "Not now";

    private static KeyValuePair<string, string>[] EndedTogetherActions() => [new("BringAgentsBack", "Bring the agents back")];

    /// <summary>What happened, and how many of them were at work when that is not all of them.</summary>
    internal static string EndedTogether(int ended, int atWork, DateTimeOffset at, DateTimeOffset now, bool closed)
    {
        var time = at.ToString(at.Date == now.Date ? "HH:mm" : "MMM d, HH:mm", CultureInfo.InvariantCulture);
        var why = closed ? "because their terminals were closed" : "because their terminals were gone";
        var chosen = atWork == ended ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" {atWork} of them {(atWork == 1 ? "was" : "were")} at work.");
        return string.Create(CultureInfo.InvariantCulture, $"{ended} agents ended at {time}, {why}.{chosen}");
    }

    internal static string BringBackAgents(int atWork) => string.Create(CultureInfo.InvariantCulture, $"Bring {atWork} back");

    internal static string ComingBack(int count) =>
        count == 1 ? "1 agent comes back." : string.Create(CultureInfo.InvariantCulture, $"{count} agents come back, a few at a time.");
}
