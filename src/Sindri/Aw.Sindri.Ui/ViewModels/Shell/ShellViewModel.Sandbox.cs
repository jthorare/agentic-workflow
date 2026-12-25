namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Sandbox card's follow (<see cref="ShellViewModel"/>, continued; sandbox spec 8, #2775): read once on connect, then only while System or Settings is shown, and immediately on opening either page.</summary>
internal sealed partial class ShellViewModel
{
    private bool _sandboxInitialized;
    private Uri? _sandboxUrl;
    private int _sandboxConnection = -1;

    private void InitSandbox()
    {
        Health.Follow(RefreshSandbox);
        Health.OnTick(() =>
        {
            if (IsSystem || IsSettings)
            {
                Health.Sandbox.Age();
            }
        });
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(CurrentPage), StringComparison.Ordinal)
                && (IsSystem || IsSettings)
                && !Health.IsNotRunning
                && Health.ApiUrl() is { } url)
            {
                _ = Health.Sandbox.Refresh(url, CancellationToken.None);
            }
        };
    }

    private async Task RefreshSandbox(Uri url, CancellationToken cancellationToken)
    {
        var connection = Health.ConnectionEpoch;
        if (!url.Equals(_sandboxUrl) || connection != _sandboxConnection)
        {
            _sandboxInitialized = false;
        }

        if (_sandboxInitialized && !IsSystem && !IsSettings)
        {
            return;
        }

        if (await Health.InTurn(() => Health.Sandbox.TryRefresh(url, cancellationToken), IsSystem || IsSettings).ConfigureAwait(true))
        {
            _sandboxInitialized = true;
            _sandboxUrl = url;
            _sandboxConnection = connection;
        }
    }
}
