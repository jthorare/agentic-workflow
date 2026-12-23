using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Worktrees page in the shell (<see cref="ShellViewModel"/>, continued; boards PR 4, D13). It is not a tab: the palette and System's Worktrees link open it. It reads while it is the page shown.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Worktrees page.</summary>
    public WorktreesPageViewModel WorktreesPage { get; private set; }

    /// <summary>True on Worktrees.</summary>
    public bool IsWorktrees => CurrentPage == PageId.Worktrees;

    [MemberNotNull(nameof(WorktreesPage))]
    private void InitWorktrees()
    {
        // Open in Rex goes to the Agents page, where the bound session's row and its Focus are.
        WorktreesPage = new WorktreesPageViewModel(_api, _clock) { OpenSession = _ => GoTo(PageId.Agents) };
        Health.Follow(WorktreesPage.Connected);
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWorktrees), StringComparison.Ordinal))
            {
                WorktreesPage.SetShown(IsWorktrees);
            }
        };
    }
}
