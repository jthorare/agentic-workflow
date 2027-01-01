namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Where "Try it" stands.</summary>
internal enum TryStage
{
    /// <summary>Nothing is tried; the Workshop is a plain browser.</summary>
    None,

    /// <summary>The card's worktree and its steps are being read.</summary>
    Reading,

    /// <summary>The repo has no workshop file.</summary>
    NoFile,

    /// <summary>An agent was asked to write the workshop file.</summary>
    Asked,

    /// <summary>A draft of the workshop file shows, unsaved.</summary>
    Draft,

    /// <summary>A person has to read and approve the steps.</summary>
    Ask,

    /// <summary>The steps start one after the other.</summary>
    Starting,

    /// <summary>The app answers, and its page shows.</summary>
    Live,

    /// <summary>The app was stopped.</summary>
    Stopped,

    /// <summary>A server ended by itself.</summary>
    Crashed,

    /// <summary>Stop couldn't end everything.</summary>
    Stuck,

    /// <summary>A step didn't get done or ready.</summary>
    Failed,

    /// <summary>Sindri couldn't read or start.</summary>
    Error,
}
