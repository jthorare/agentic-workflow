namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>One isolated side-by-side persona pane displayed in Split Personas view.</summary>
/// <param name="Id">Unique persona identifier.</param>
/// <param name="Label">Pane title shown to the user.</param>
/// <param name="StorageKey">Isolated cookie and storage partition key.</param>
/// <param name="CookieCount">Number of cookies currently stored in this persona's isolated jar.</param>
/// <param name="StorageCount">Number of storage entries currently stored in this persona's partition.</param>
/// <param name="IsActive">True when this persona pane is focused.</param>
#pragma warning disable MA0182 // why: used by SplitPersonasViewModel (wired by the stage shell PR)
internal sealed record PersonaPaneRow(
    string Id,
    string Label,
    string StorageKey,
    int CookieCount,
    int StorageCount,
    bool IsActive);
#pragma warning restore MA0182
