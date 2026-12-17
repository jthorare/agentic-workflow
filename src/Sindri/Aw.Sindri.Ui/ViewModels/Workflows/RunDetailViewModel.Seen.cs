namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>When the open run is marked seen (<see cref="RunDetailViewModel"/>, continued; #5368).</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>True while the window is shown, not minimised and active.</summary>
    internal bool InFront { get; private set; }

    /// <summary>The window came forward or went away.</summary>
    /// <param name="inFront">True while the window is shown, not minimised and active.</param>
    /// <returns>A task that completes when a waiting mark is sent.</returns>
    internal Task SetInFront(bool inFront)
    {
        InFront = inFront;
        return Task.CompletedTask;
    }
}
