using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>A terminal of one session. It streams from the moment it is made until it is disposed.</summary>
internal interface IWallTerminal : IDisposable
{
    /// <summary>Gets what draws the screen.</summary>
    public Control View { get; }

    /// <summary>Gets a value indicating whether the stream ended for good: only "Retry" would start it again.</summary>
    public bool IsOver => false;

    /// <summary>Takes "Type" and "Fit to phone" out of the view, for a screen that puts them beside the session's name.</summary>
    /// <returns>The buttons, or null for a terminal without any.</returns>
    public Control? TakeTools() => null;

    /// <summary>Takes the key row out of the view, for a screen with one row for several terminals.</summary>
    /// <returns>The row, or null for a terminal without one.</returns>
    public Control? TakeKeys() => null;
}
