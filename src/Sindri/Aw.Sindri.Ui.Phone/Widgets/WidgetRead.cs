namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>What one computer said for the widgets. A list it didn't answer is null and keeps what was there.</summary>
/// <param name="State">How the read ended.</param>
/// <param name="NeedsYou">What waits on the owner.</param>
/// <param name="Reviews">The pull requests that wait for the owner's review.</param>
/// <param name="Boards">The boards.</param>
internal sealed record WidgetRead(WidgetReadState State, WidgetSection? NeedsYou = null, WidgetSection? Reviews = null, WidgetSection? Boards = null);
