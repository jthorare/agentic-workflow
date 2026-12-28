using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Instructions;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Settings' standing instructions in the shell (<see cref="ShellViewModel"/>, continued): read when Settings opens and, while it is shown, again on connect and after every event.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The standing instructions card; it keeps what was typed while the app runs.</summary>
    public StandingInstructionsViewModel StandingInstructions => field ??= InitStandingInstructions();

    private StandingInstructionsViewModel InitStandingInstructions()
    {
        var card = new StandingInstructionsViewModel(Health.ApiUrl, _api);
        Health.Follow((_, token) => CurrentPage == PageId.Settings ? card.Refresh(token) : Task.CompletedTask);
        Health.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(HealthViewModel.IsNotRunning), StringComparison.Ordinal) && Health.IsNotRunning)
            {
                card.Stopped();
            }
        };
        return card;
    }
}
