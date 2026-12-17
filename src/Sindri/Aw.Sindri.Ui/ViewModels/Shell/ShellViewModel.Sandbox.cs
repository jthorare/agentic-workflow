namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Sandbox card's follow (<see cref="ShellViewModel"/>, continued; sandbox spec 8, #2775): read once on connect, then only while System or Settings is shown, and immediately on opening either page.</summary>
internal sealed partial class ShellViewModel
{
    private bool _sandboxInitialized;

    private void InitSandbox()
    {
        Health.Follow((url, token) =>
        {
            if (!_sandboxInitialized || IsSystem || IsSettings)
            {
                _sandboxInitialized = true;
                return Health.Sandbox.Refresh(url, token);
            }

            return Task.CompletedTask;
        });
        PropertyChanged += (_, e) =>
        {
            if ((string.Equals(e.PropertyName, nameof(IsSystem), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(IsSettings), StringComparison.Ordinal))
                && (IsSystem || IsSettings)
                && Health.ApiUrl() is { } url)
            {
                _ = Health.Sandbox.Refresh(url, CancellationToken.None);
            }
        };
    }
}
