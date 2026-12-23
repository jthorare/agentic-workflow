using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>A read-only terminal of one session. It streams from the moment it is made until it is disposed.</summary>
internal interface IWallTerminal : IDisposable
{
    /// <summary>Gets what draws the screen.</summary>
    public Control View { get; }
}
