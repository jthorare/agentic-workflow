#pragma warning disable MA0182 // see TerminalViewViewModel.cs
namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>
/// The terminal view (continued): the read-only preview (boards spec PR 4, F6). Serve opens a Rex block that is not a live agent block read-only and says so in `ready`:
/// the screen still shows, the pane never takes the keys, and a strip offers Open in Rex.
/// </summary>
internal sealed partial class TerminalViewViewModel
{
    /// <summary>Raised by Open in Rex on the read-only strip, with the target's Rex block.</summary>
    internal event EventHandler<TerminalRexEventArgs>? OpenInRexRequested;

    /// <summary>True while the pane shows a screen Sindri may not type into.</summary>
    public bool IsReadOnly { get; private set; }

    /// <summary>The strip's sentence; empty when the pane takes keys.</summary>
    public string ReadOnlyText => IsReadOnly ? Labels.TerminalReadOnly : string.Empty;

    /// <summary>True when the strip has its button: the pane is read-only and the target names a Rex block.</summary>
    public bool CanOpenInRex => IsReadOnly && Target is { RexBlock.Length: > 0 };

    /// <summary>The `ready` message said whether the pane is a read-only preview. A read-only pane gives the keys back to the list at once.</summary>
    /// <param name="readOnly">True for a preview.</param>
    internal void ReadOnlyPreview(bool readOnly)
    {
        if (readOnly == IsReadOnly)
        {
            return;
        }

        IsReadOnly = readOnly;
        if (readOnly && Side == TerminalSide.Pane)
        {
            Side = TerminalSide.List;
        }

        Refresh();
    }

    /// <summary>Open in Rex on the read-only strip.</summary>
    public void OpenInRex()
    {
        if (CanOpenInRex && Target is { } target)
        {
            OpenInRexRequested?.Invoke(this, new TerminalRexEventArgs(target.RexBlock));
        }
    }
}
