namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>Where the Worktrees page's sweep stands.</summary>
internal enum SweepPhase
{
    /// <summary>Nothing asked.</summary>
    Idle,

    /// <summary>The dry run is on its way.</summary>
    Checking,

    /// <summary>The dry run answered: the page asks Confirm or Keep.</summary>
    Asking,

    /// <summary>The sweep is removing.</summary>
    Sweeping,
}
