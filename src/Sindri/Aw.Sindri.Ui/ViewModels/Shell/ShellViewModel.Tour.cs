using Aw.Sindri.Ui.ViewModels.Tour;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The first-run tour in the shell (<see cref="ShellViewModel"/>, continued; #6111).</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The five-step first-run tour overlay.</summary>
    public FirstTourViewModel Tour { get; }

    internal void OpenTour()
    {
        NewAgent.Close();
        Mate.Close();   // before the tour: closing the drawer posts focus back, and the tour's own focus must come after it
        Tour.Open();
        Palette.Close();
        Shortcuts.Close();
        QuickAdd.Close();
    }

    internal bool OfferFirstTour() => State == ShellState.Normal && !IsSheetOpen && !IsTourBlockedByLayer() && Tour.OpenIfFirstRun();

    private bool IsTourBlockedByLayer() =>
        Palette.IsOpen || Shortcuts.IsOpen || Create.IsOpen || NewIssue.IsOpen || QuickAdd.IsOpen || NewAgent.IsOpen || Mate.IsOpen;

    private void RememberTourDone()
    {
        if (!_preferences.TourDone)
        {
            Remember(static p => p with { TourDone = true });
        }
    }
}
