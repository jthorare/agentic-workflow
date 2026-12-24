namespace Aw.Sindri.Ui.Views.Agents;

/// <summary>Text pasted into the pane (agents spec 15.3): the clipboard's text, never empty, with the session key open when the paste started.</summary>
/// <param name="text">The text.</param>
/// <param name="targetKey">The session key open when the paste started, or null.</param>
internal sealed class TerminalPasteEventArgs(string text, string? targetKey = null) : EventArgs
{
    /// <summary>The clipboard's text.</summary>
    public string Text { get; } = text;

    /// <summary>The session key open when the paste started, or null.</summary>
    public string? TargetKey { get; } = targetKey;
}
