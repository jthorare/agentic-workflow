using Aw.Sindri.Ui.Api.Setup;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>One scanned or dropped repository row in <see cref="SetupRepoFormViewModel"/> (first-run spec §4.3).</summary>
internal sealed class SetupScanRepoViewModel : ObservableObject
{
    private readonly Func<bool> _isLocked;
    private readonly Action _onTickChanged;
    private readonly bool _ready;

    internal SetupScanRepoViewModel(RepoScanRowView row, Func<bool> isLocked, Action onTickChanged, bool ticked = false)
    {
        (_isLocked, _onTickChanged) = (isLocked, onTickChanged);
        Path = row.Path;
        Host = row.Host;
        Slug = row.Slug;
        Known = row.Known;
        InProfile = row.InProfile;
        Worktrees = row.Worktrees;
        Title = string.IsNullOrEmpty(row.Slug) ? row.Path : row.Slug;
        Subtitle = string.IsNullOrEmpty(row.Slug) ? Labels.SetupScanNoRemote : row.Path;
        IsTicked = !row.InProfile && (ticked || row.Known);
        _ready = true;
    }

    /// <summary>The checkout's real path.</summary>
    public string Path { get; }

    /// <summary>The origin's host, or null.</summary>
    public string? Host { get; }

    /// <summary>The origin's owner/name, or null.</summary>
    public string? Slug { get; }

    /// <summary>The primary line: slug when present, otherwise path.</summary>
    public string Title { get; }

    /// <summary>The secondary line: path when slug is shown, otherwise "no remote".</summary>
    public string Subtitle { get; }

    /// <summary>True when the connected GitHub account worked on this repo lately.</summary>
    public bool Known { get; }

    /// <summary>True when the profile already names this repo.</summary>
    public bool InProfile { get; private set; }

    /// <summary>How many linked worktrees fold into this checkout.</summary>
    public int Worktrees { get; }

    /// <summary>True when the checkout has linked worktrees.</summary>
    public bool HasWorktrees => Worktrees > 0;

    /// <summary>"worktrees: N", or empty when none.</summary>
    public string WorktreesText => Worktrees > 0 ? Labels.SetupScanWorktrees(Worktrees) : string.Empty;

    /// <summary>True when ticked for adding.</summary>
    public bool IsTicked
    {
        get;
        set
        {
            if (field == value || (InProfile && value) || (!InProfile && _ready && _isLocked()))
            {
                return;
            }

            field = value;
            if (_ready)
            {
                OnChanged(nameof(IsTicked));
                _onTickChanged();
            }
        }
    }

    /// <summary>True when the checkbox can be toggled.</summary>
    public bool CanTick => !InProfile && !_isLocked();

    /// <summary>What failed when adding this repo, in plain words; empty otherwise.</summary>
    public string ErrorText { get; private set; } = string.Empty;

    /// <summary>True when this row shows an inline add error.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>Accessible name for the row's checkbox.</summary>
    public string TickName => string.Equals(Title, Path, StringComparison.Ordinal) ? Path : Title + ", " + Path;

#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties of the view model
    /// <summary>The known chip text.</summary>
    public string KnownChipText => Labels.SetupScanKnown;

    /// <summary>The added chip text.</summary>
    public string InProfileText => Labels.SetupScanAdded;
#pragma warning restore CA1822, MA0041

    /// <summary>Marks the repo as added to the profile.</summary>
    internal void MarkAdded()
    {
        InProfile = true;
        IsTicked = false;
        ClearError();
        OnChanged(nameof(InProfile));
        OnChanged(nameof(CanTick));
    }

    /// <summary>Sets or clears the tick when the repo is not already in the profile.</summary>
    internal void SetTicked(bool ticked)
    {
        if (!InProfile)
        {
            IsTicked = ticked;
        }
    }

    /// <summary>Shows a plain-word error for this repo.</summary>
    internal void SetError(string sentence)
    {
        ErrorText = sentence;
        OnChanged(nameof(ErrorText));
        OnChanged(nameof(HasError));
    }

    /// <summary>Clears any inline add error on this repo.</summary>
    internal void ClearError()
    {
        if (ErrorText.Length > 0)
        {
            ErrorText = string.Empty;
            OnChanged(nameof(ErrorText));
            OnChanged(nameof(HasError));
        }
    }

    /// <summary>Notifies that the form's send lock changed.</summary>
    internal void RefreshLock() => OnChanged(nameof(CanTick));
}
