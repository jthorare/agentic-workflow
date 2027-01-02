using System.ComponentModel;
using Aw.Sindri.Ui.ViewModels.NeedsYou;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The sheet for an agent at the daily budget, in the shell (<see cref="ShellViewModel"/>, continued; issue 5696).</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The sheet. It waits while the New agent form or the detail sheet is open: they share its place.</summary>
    public ExtraUsageSheetViewModel ExtraUsage => field ??= new ExtraUsageSheetViewModel(_api, Health.ApiUrl, _clock);

    private void WireExtraUsage()
    {
        Health.FollowOnBeat(ExtraUsage.Refresh);
        PropertyChanged += CoverExtraUsage;
        NewAgent.PropertyChanged += CoverExtraUsage;
    }

    private void CoverExtraUsage(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(IsSheetShown), StringComparison.Ordinal)
            || string.Equals(e.PropertyName, nameof(NewAgent.IsOpen), StringComparison.Ordinal))
        {
            ExtraUsage.SetCovered(IsSheetShown || NewAgent.IsOpen);
        }
    }
}
