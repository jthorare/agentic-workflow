namespace Aw.Sindri.Ui.Phone.LiveWall;

// Which of the panes is typed in: the picked session's. The one key row under the panes is that pane's own.
internal sealed partial class PhoneWallViewModel
{
    /// <summary>Gets the pane that is typed in, or null without panes.</summary>
    public WallPane? Typed { get; private set; }

    /// <summary>The keyboard went to a pane.</summary>
    /// <param name="pane">Which one.</param>
    internal void Type(WallPane pane)
    {
        var at = Panes.IndexOf(pane);
        if (at >= 0 && !ReferenceEquals(pane, Typed))
        {
            _selected = _terminals[at].Ref;
            Sync();
        }
    }

    private void Mark()
    {
        var at = _terminals.FindIndex(t => string.Equals(t.Ref, _selected, StringComparison.Ordinal));
        var typed = at >= 0 && at < Panes.Count ? Panes[at] : Panes.FirstOrDefault();
        foreach (var pane in Panes)
        {
            pane.IsTyped = Panes.Count > 1 && ReferenceEquals(pane, typed);   // one pane needs no mark
        }

        Typed = typed;
        OnChanged(nameof(Typed));   // its name may have changed
    }
}
