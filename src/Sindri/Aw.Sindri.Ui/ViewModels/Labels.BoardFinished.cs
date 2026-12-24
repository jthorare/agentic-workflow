using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Words for a board's finished cards.</summary>
internal static partial class Labels
{
    /// <summary>Heading of the fold of finished cards.</summary>
    internal const string BoardFinished = "Finished";

    /// <summary>Reopen button of a finished card.</summary>
    internal const string BoardReopen = "Reopen";

    /// <summary>Accessible name of the fold.</summary>
    internal static string BoardFinishedCount(int count) => string.Create(CultureInfo.InvariantCulture, $"Finished ({count})");

    /// <summary>The link that draws every finished card.</summary>
    internal static string BoardShowAllFinished(int count) => string.Create(CultureInfo.InvariantCulture, $"Show all {count}");

    /// <summary>The link that reads the next page of finished cards.</summary>
    internal static string BoardShowMoreFinished(int page) => string.Create(CultureInfo.InvariantCulture, $"Show {page} more");

    /// <summary>Accessible name of one Reopen button.</summary>
    internal static string BoardReopenName(string title) => $"Reopen {title}";
}
