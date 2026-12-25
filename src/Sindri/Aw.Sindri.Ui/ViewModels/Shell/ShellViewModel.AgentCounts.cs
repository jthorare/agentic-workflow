using System.Globalization;
using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Agents counts in the shell (<see cref="ShellViewModel"/>, continued; U11a T5): the tab's count and the tray's line follow the status' session counts.</summary>
internal sealed partial class ShellViewModel
{
    // Every status carries the counts, whatever page is visible; the tab shows the live figure, the tray adds its line.
    partial void InitAgentCounts()
    {
        // #4001: keep the last live figure marked stale while Sindri isn't running, and clear the stale mark when it returns.
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(State), StringComparison.Ordinal))
            {
                ShowTabCount(LiveText(), stale: IsNotRunning);
            }
        };
        Health.PropertyChanged += OnSessionsChanged;
    }

    private void OnSessionsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(HealthViewModel.Sessions), StringComparison.Ordinal))
        {
            ShowTabCount(LiveText(), stale: IsNotRunning);
            if (Health.Sessions is { } counts)
            {
                Agents.ObserveCounts(counts.Live, counts.Asking);
            }

            Reattend();
        }
    }

    private string LiveText() => Health.Sessions is { } sessions ? sessions.Live.ToString(CultureInfo.InvariantCulture) : "";

    private void ShowTabCount(string live, bool stale)
    {
        Agents.ShowNavCount(live, stale);
        ShowPageCount(PageId.Agents, live, stale);
    }
}
