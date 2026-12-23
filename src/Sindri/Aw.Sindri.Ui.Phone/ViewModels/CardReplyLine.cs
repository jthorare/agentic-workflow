namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One earlier reply of a card.</summary>
/// <param name="Head">Who sent it and when.</param>
/// <param name="Text">What it said, as plain text.</param>
internal sealed record CardReplyLine(string Head, string Text);
