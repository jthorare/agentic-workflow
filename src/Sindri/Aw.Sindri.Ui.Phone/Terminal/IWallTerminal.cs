using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>A read-only terminal of one session. It streams from the moment it is made until it is disposed.</summary>
internal interface IWallTerminal : IDisposable
{
    /// <summary>Gets what draws the screen.</summary>
    public Control View { get; }

    /// <summary>Takes "Type" and "Fit to phone" out of the view, for a screen that puts them beside the session's name.</summary>
    /// <returns>The buttons, or null for a terminal without any.</returns>
    public Control? TakeTools() => null;

    /// <summary>Takes the key row out of the view, for a screen with one row for several terminals.</summary>
    /// <returns>The row, or null for a terminal without one.</returns>
    public Control? TakeKeys() => null;

    /// <summary>The same session has another id now: the picture stays, and the next dial asks for it by that one.</summary>
    /// <param name="target">The session.</param>
    public void Retarget(WallTarget target)
    {
    }
}
