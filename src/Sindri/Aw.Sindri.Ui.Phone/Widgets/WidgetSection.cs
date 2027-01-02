namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>One list of a computer: how many there are, and the first ones.</summary>
/// <param name="Count">How many there are.</param>
/// <param name="Rows">The first ones.</param>
internal sealed record WidgetSection(int Count, IReadOnlyList<WidgetItemSummary> Rows);
