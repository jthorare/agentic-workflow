using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's reaction to the health view's changes (<see cref="ShellViewModel"/>, continued).</summary>
internal sealed partial class ShellViewModel
{
    private void OnHealthChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(HealthViewModel.State):
                Changed(_stateProperties);
                Start.Observe(State);

                Reattend();
                Announce();
                break;
            case nameof(HealthViewModel.Reason):
                OnChanged(e.PropertyName);
                Announce();
                break;
            case nameof(HealthViewModel.ReasonDetail):
                OnChanged(e.PropertyName);
                break;
            default:
                break;
        }
    }

    /// <summary>Restart Sindri in the Unreadable banner: ask the running one to stop, then start the installed build.</summary>
    /// <returns>A task that ends when the restart was started or refused.</returns>
    internal Task RestartSindri() => Health.ApiUrl() is { } url ? Start.Restart(() => _api.RestartSindri(url, CancellationToken.None)) : Task.CompletedTask;
}
