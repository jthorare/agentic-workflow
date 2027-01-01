using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>What a tab with a list and a picked item draws them with.</summary>
/// <param name="Rows">What draws the rows beside the picked item.</param>
/// <param name="Stacked">What draws every item on the closed phone.</param>
/// <param name="Side">What scrolls the picked item.</param>
/// <param name="Beside">What draws the picked item.</param>
internal sealed record PickListParts(ItemsControl Rows, ItemsControl Stacked, ScrollViewer Side, ItemsControl Beside);
