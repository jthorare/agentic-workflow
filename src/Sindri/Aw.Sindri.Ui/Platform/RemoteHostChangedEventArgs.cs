namespace Aw.Sindri.Ui.Platform;

/// <summary>A keeper the app started printed a new state line, or ended.</summary>
/// <param name="row">The host's row after the change.</param>
public sealed class RemoteHostChangedEventArgs(RemoteHostRow row) : EventArgs
{
    /// <summary>Gets the host's row after the change.</summary>
    public RemoteHostRow Row { get; } = row;
}
