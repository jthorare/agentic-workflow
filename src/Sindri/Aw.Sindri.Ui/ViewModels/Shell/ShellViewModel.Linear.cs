using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Work page's Linear view in the shell (<see cref="ShellViewModel"/>, continued; Linear hub spec §3): it reads while Work is the page shown, and its Connect Linear button opens Settings.</summary>
internal sealed partial class ShellViewModel
{
    // How often the Linear changes are read while Work's list is not shown.
    private static readonly TimeSpan _linearEvery = TimeSpan.FromSeconds(60);

    /// <summary>The Work page's Linear view: its switch, list and since-you-looked strip.</summary>
    public LinearWorkViewModel Linear { get; private set; }

    /// <summary>The Linear "New issue" dialog (`C` on the Linear view).</summary>
    public NewLinearIssueViewModel NewIssue { get; private set; }

    /// <summary>
    /// True while the page shown pins its own head and scrolls its own rows, so the shell's page scroller stands still: Projects, Work on the board, and Work on the
    /// Linear view, whose filter row stays under the tabs while the updates and the issues scroll (#5256). Work's Sindri view scrolls with the page as before.
    /// </summary>
    public bool IsFixedPage => IsProjects || IsWorkshop || IsBoardShown || IsWallShown || (IsWork && Board.IsList && Linear.IsLinear);

    [MemberNotNull(nameof(Linear), nameof(NewIssue))]
    private void InitLinear()
    {
        Linear = new LinearWorkViewModel(_api, _store, _clock);
        NewIssue = new NewLinearIssueViewModel(_api, Health.ApiUrl, _clock);
        NewIssue.Created += (_, created) => Linear.SelectWhenShown(created.Value, NewIssue.CreatedWhileOpen);
        var follow = new SlowFollow(Health, _clock, static () => 0, () => Linear.IsActive, _linearEvery);   // no event says Linear changed: the count on Home and the tray is a minute old at most
        Health.Follow((url, token) => follow.Read(url, () => Linear.TryRefresh(url, token)));
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWork), StringComparison.Ordinal))
            {
                Linear.SetShown(IsWork && Board.IsList);
                OnChanged(nameof(IsFixedPage));   // every page change raises IsWork
                if (!IsWork)
                {
                    NewIssue.Close();   // the dialog is Work's; its draft is offered again
                }
            }
        };
        Linear.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(LinearWorkViewModel.IsLinear), StringComparison.Ordinal))
            {
                Changed(nameof(IsFixedPage), nameof(WorkCreateText), nameof(CanWorkCreate), nameof(WorkCreateTip));
            }
            else if (string.Equals(e.PropertyName, nameof(LinearWorkViewModel.CanCreate), StringComparison.Ordinal)
                || string.Equals(e.PropertyName, nameof(LinearWorkViewModel.CreateText), StringComparison.Ordinal)
                || string.Equals(e.PropertyName, nameof(LinearWorkViewModel.CreateTip), StringComparison.Ordinal))
            {
                Changed(nameof(WorkCreateText), nameof(CanWorkCreate), nameof(WorkCreateTip));
            }
        };
        Linear.ConnectRequested += (_, _) => GoTo(PageId.Connections);   // Connect Linear and Reconnect open the Connections page, a top tab
    }

    // L switches Work between Sindri and Linear from anywhere on the page; C creates an item, and on the Linear view opens the New issue dialog.
    // The row keys belong to the Linear rows on the Linear view (J / K select, Enter opens, / focuses the filter bar), never to the hidden queue; Y has no action there. In a sheet J, K and Enter go to the sheet.
    private bool LinearKeyPressed(string key, bool inSheet)
    {
        if (!IsWork || !Board.IsList)
        {
            return false;
        }

        if (string.Equals(key, "L", StringComparison.Ordinal))
        {
            Linear.Toggle();
            return true;
        }

        return Linear.IsLinear && LinearViewKey(key, inSheet);
    }

    // The keys of the Linear view itself.
    private bool LinearViewKey(string key, bool inSheet)
    {
        switch (key)
        {
            case "J" or "K" when !inSheet:
                Linear.Move(key == "J" ? 1 : -1);
                return true;
            case "C":
                OpenNewIssue();
                return true;
            case "Enter" when !inSheet:
                _ = Linear.OpenSelected();
                return true;
            case "/" when !inSheet:
                Linear.FocusFilters();
                return true;
            case "/" or "Y":
                return true;   // swallowed: / in a sheet, and Y, which has no action here
            default:
                return false;
        }
    }

    /// <summary>Opens the New issue dialog (`C` on the Linear view, or its header button); the draft a close left is offered again.</summary>
    internal void OpenNewIssue()
    {
        if (!NewIssue.IsOpen && Linear.CanCreate)
        {
            _ = NewIssue.Open(CancellationToken.None);
        }
    }
}
