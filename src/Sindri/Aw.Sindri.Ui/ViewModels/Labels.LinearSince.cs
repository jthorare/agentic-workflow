using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a since-you-looked group's header (<see cref="Labels"/>, continued; #5228).</summary>
internal static partial class Labels
{
    /// <summary>The part of a group's count that says how many issues the whole card holds.</summary>
    /// <param name="count">The group's issues.</param>
    /// <param name="total">Every issue of the card.</param>
    /// <returns>"of 361"; empty when the group is the whole card.</returns>
    internal static string LinearSinceOf(int count, int total) => total > count ? string.Create(CultureInfo.InvariantCulture, $"of {total}") : string.Empty;

    /// <summary>A group's count for a screen reader.</summary>
    /// <param name="count">The group's issues.</param>
    /// <param name="total">Every issue of the card.</param>
    /// <returns>"320 of 361 items", or "1 item" when the group is the whole card.</returns>
    internal static string LinearSinceCountName(int count, int total) => total > count
        ? string.Create(CultureInfo.InvariantCulture, $"{count} of {total} items")
        : string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "item" : "items")}");

    /// <summary>What Mark all seen covers, said on a group's header while it stays at the top of a long list.</summary>
    /// <param name="total">Every issue of the card.</param>
    /// <returns>"Mark all seen covers all 361".</returns>
    internal static string LinearMarkAllSeenCovers(int total) => string.Create(CultureInfo.InvariantCulture, $"{LinearMarkAllSeen} covers all {total}");
}
