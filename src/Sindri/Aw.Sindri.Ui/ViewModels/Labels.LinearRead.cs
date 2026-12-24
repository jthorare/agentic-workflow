namespace Aw.Sindri.Ui.ViewModels;

// The lines of a failed list read on the Work page's Linear view (#5259).
internal static partial class Labels
{
    /// <summary>The line when the API cannot be reached.</summary>
    internal const string LinearSindriDown = "Sindri isn't answering";

    /// <summary>The line when Sindri answers but its views are stalled (#5259).</summary>
    /// <param name="code">The refusal's code.</param>
    /// <returns>"Sindri's views are stalled, so this list can't update (SND-VIEW-001)".</returns>
    internal static string LinearViewsStalled(string code) => $"Sindri's views are stalled, so this list can't update ({code})";

    /// <summary>The line when Sindri answers but its views rebuild or are behind (#5259).</summary>
    /// <param name="code">The refusal's code.</param>
    /// <returns>"Sindri is rebuilding its views, so this list can't update yet (SND-API-010)".</returns>
    internal static string LinearViewsRebuilding(string code) => $"Sindri is rebuilding its views, so this list can't update yet ({code})";

    /// <summary>The line when Sindri refused the list read for any other reason (#5259).</summary>
    /// <param name="reason">The refusal's own detail and code.</param>
    /// <returns>"Couldn't load your issues. " and the reason.</returns>
    internal static string LinearReadRefused(string reason) => "Couldn't load your issues. " + reason;

    /// <summary>The line where the rows go when no list read has answered yet (#5259).</summary>
    internal const string LinearListUnread = "Couldn't load your issues";
}
