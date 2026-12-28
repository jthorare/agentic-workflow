using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words for an issue or a sync failure that Work's Linear view says once (<see cref="Labels"/>, continued; issue 3094).</summary>
internal static partial class Labels
{
    /// <summary>"Since 22:05 · SND-LINEAR-010", under the failing feed's reason; either part alone when the other is unknown.</summary>
    internal static string LinearFeedDetail(string lastSynced, string code)
    {
        var since = lastSynced.Length > 0 ? "Since " + lastSynced : string.Empty;
        return since.Length > 0 && code.Length > 0 ? since + " · " + code : since + code;
    }

    /// <summary>A group whose loaded rows the since-you-looked card shows.</summary>
    internal const string LinearAllAbove = "Listed above, under Since you last looked";

    /// <summary>A group some of whose loaded rows the since-you-looked card shows.</summary>
    /// <param name="count">How many the card shows.</param>
    /// <returns>"2 more above, under Since you last looked".</returns>
    internal static string LinearSomeAbove(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} more above, under Since you last looked");
}
