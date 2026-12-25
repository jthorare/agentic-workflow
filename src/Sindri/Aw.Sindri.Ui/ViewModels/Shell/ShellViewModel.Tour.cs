using Aw.Sindri.Ui.ViewModels.Tour;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The first-run tour in the shell (<see cref="ShellViewModel"/>, continued; #6111).</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The five-step first-run tour overlay.</summary>
    public FirstTourViewModel Tour { get; }

    /// <summary>Opens or replays the first-run tour from step 1.</summary>
    internal void OpenTour() => Tour.Open();

    /// <summary>Opens the first-run tour once for a new user when connected and no other layer is open.</summary>
    /// <returns>True when the tour opened.</returns>
    internal bool OfferFirstTour() => Tour.OpenIfFirstRun();
}
