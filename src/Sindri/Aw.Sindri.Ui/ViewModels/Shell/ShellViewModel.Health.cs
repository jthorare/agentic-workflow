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

    /// <summary>Restart Sindri, from the Unreadable banner or a page: ask the one that gave the unreadable answer, else the one the app reads, to stop, then start the installed build.</summary>
    /// <returns>A task that ends when the restart was started or refused.</returns>
    internal Task RestartSindri()
    {
        var from = Health.State == ShellState.Unreadable ? Health.UnreadableFrom : Health.ApiUrl() ?? Health.UnreadableFrom;   // a page's button is there while the health answer is good
        if (from is { } url)
        {
            return Start.Restart(() => _api.RestartSindri(url, CancellationToken.None));
        }

        Start.NoAddressToRestart();
        return Task.CompletedTask;
    }

    // Keeps a page's Restart Sindri button and refusal note in step with Start without making the page reference Shell.
    private void WireRestart(PageRestart target)
    {
        target.Sync(Start.CanStart, Start.IsRestarting, Start.RestartProblem);
        target.Requested += (_, _) => _ = RestartSindri();
        Start.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(SindriStartViewModel.IsRestarting), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(SindriStartViewModel.RestartProblem), StringComparison.Ordinal))
            {
                target.Sync(Start.CanStart, Start.IsRestarting, Start.RestartProblem);
            }
        };
    }
}
