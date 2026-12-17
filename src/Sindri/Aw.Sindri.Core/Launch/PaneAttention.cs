namespace Aw.Sindri.Core.Launch;

/// <summary>How much of the owner's attention an open pane has (boards spec PR 4): it sets how often the source captures the pane.</summary>
public enum PaneAttention
{
    /// <summary>The pane has keyboard focus: 15 captures a second.</summary>
    Focused,

    /// <summary>The pane is on screen without focus: 5 captures a second.</summary>
    Visible,

    /// <summary>The pane is off screen: no capture until it shows again or a key is sent.</summary>
    Hidden,
}
