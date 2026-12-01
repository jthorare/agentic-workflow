namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>The panel's link and file launches and their Try again (<see cref="NodePanelViewModel"/>, continued).</summary>
internal sealed partial class NodePanelViewModel
{
    /// <summary>The short line shown when the launch failed: "Couldn't open the link" and the link to copy.</summary>
    public string LaunchFailedText => _launch.FailedText;

    /// <summary>Gets a value indicating whether "Try again" shows: the last link or file launch was refused.</summary>
    public bool CanRetryLaunch => _launch.CanRetry;

    /// <summary>Gets the launch Try again button's words.</summary>
    public string LaunchRetryText { get; } = Labels.TryAgain;

    /// <summary>Makes the refused link or file launch again.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal Task RetryLaunch(CancellationToken cancellationToken = default) => _launch.Retry(cancellationToken);

    /// <summary>Gets the open-file button's words.</summary>
    public string OpenFileText { get; } = Labels.ContextNodePanelOpenFile;

    /// <summary>Gets the open-file button's accessible name.</summary>
    public string OpenFileName { get; } = Labels.ContextNodePanelOpenFileName;

    /// <summary>Opens the source's file on this machine with the system's default app.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal async Task OpenLocalFile(CancellationToken cancellationToken = default)
    {
        if (_localPath is { Length: > 0 } path)
        {
            _ = await _launch.OpenPath(path, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Opens the source (Enter): the file on this machine when the node has one, else the link in the system's browser. The "Open source" button opens the link only (<see cref="OpenLink"/>).</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal async Task OpenSource(CancellationToken cancellationToken = default)
    {
        if (HasOpenFile)
        {
            await OpenLocalFile(cancellationToken).ConfigureAwait(true);
        }
        else
        {
            await OpenLink(cancellationToken).ConfigureAwait(true);
        }
    }
}
