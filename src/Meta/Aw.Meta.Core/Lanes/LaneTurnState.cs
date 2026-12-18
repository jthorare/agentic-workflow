namespace Aw.Meta.Core.Lanes;

/// <summary>Whether a lane's Claude is in a turn, as far as its sessions record says.</summary>
internal enum LaneTurnState
{
    /// <summary>The record says nothing this build knows: no Claude under the pane, no status (an older Claude Code) or a new word. The screen decides.</summary>
    Unsaid = 0,

    /// <summary>The Claude is at its prompt ("idle", or "shell" while a background shell runs).</summary>
    AtPrompt = 1,

    /// <summary>A turn runs ("busy"), or a dialog is open ("waiting"), which may be the turn's own question.</summary>
    Running = 2,

    /// <summary>The record can't be read at the moment: the lane is neither busy nor idle.</summary>
    Unreadable = 3,
}
