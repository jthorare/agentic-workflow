using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's reaction to the health view's changes (<see cref="ShellViewModel"/>, continued).</summary>
internal sealed partial class ShellViewModel
{
    // The pill, the Control plane card and the live region say Starting too, not only the card (#3672, #3703).
    private void OnStartChanged(object? sender, PropertyChangedEventArgs e)
    {
        var starting = string.Equals(e.PropertyName, nameof(SindriStartViewModel.IsStarting), StringComparison.Ordinal);
        if (starting || string.Equals(e.PropertyName, nameof(SindriStartViewModel.Seconds), StringComparison.Ordinal))
        {
            Health.ShowStarting(Start.IsStarting, Start.Seconds);
        }

        if (starting)
        {
            Announce();
        }
    }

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

    /// <summary>Restart Sindri in the Unreadable banner: ask the one that gave the unreadable answer to stop, then start the installed build.</summary>
    /// <returns>A task that ends when the restart was started or refused.</returns>
    internal Task RestartSindri()
    {
        if (Health.UnreadableFrom is { } url)
        {
            return Start.Restart(() => _api.RestartSindri(url, CancellationToken.None));
        }

        Start.NoAddressToRestart();
        return Task.CompletedTask;
    }
}
