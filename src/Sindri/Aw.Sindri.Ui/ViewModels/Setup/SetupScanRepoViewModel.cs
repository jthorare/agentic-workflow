using Aw.Sindri.Contracts.Setup;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>One scanned or dropped repository row in <see cref="SetupRepoFormViewModel"/> (first-run spec §4.3).</summary>
internal sealed class SetupScanRepoViewModel(RepoScanRowView row, Func<bool> isLocked, Action onTickChanged, bool ticked = false) : ObservableObject
{
    public string Path { get; } = row.Path;
    public string Title { get; } = string.IsNullOrEmpty(row.Slug) ? row.Path : row.Slug;
    public string Subtitle { get; } = string.IsNullOrEmpty(row.Slug) ? Labels.SetupScanNoRemote : row.Path;
    public bool Known { get; } = row.Known;
    public bool InProfile { get; private set; } = row.InProfile;
    public string WorktreesText { get; } = row.Worktrees > 0 ? Labels.SetupScanWorktrees(row.Worktrees) : string.Empty;
    public bool HasWorktrees => WorktreesText.Length > 0;
    public bool CanTick => !InProfile && !isLocked();
    public string ErrorText { get; private set; } = string.Empty;
    public bool HasError => ErrorText.Length > 0;
    public string TickName => string.Equals(Title, Path, StringComparison.Ordinal) ? Path : Title + ", " + Path;

    public bool IsTicked
    {
        get;
        set
        {
            if (field == value || (InProfile && value) || (!InProfile && isLocked())) { return; }
            field = value;
            OnChanged(nameof(IsTicked));
            onTickChanged();
        }
    } = !row.InProfile && (ticked || row.Known);

#pragma warning disable CA1822, MA0041 // why: the view binds these as instance properties of the view model
    public string KnownChipText => Labels.SetupScanKnown;
    public string InProfileText => Labels.SetupScanAdded;
#pragma warning restore CA1822, MA0041

    internal void MarkAdded() { (InProfile, IsTicked) = (true, false); SetError(string.Empty); OnChanged(nameof(InProfile)); OnChanged(nameof(CanTick)); }
    internal void SetTicked(bool value) => IsTicked = !InProfile && value;
    internal void SetError(string sentence) { if (!string.Equals(ErrorText, sentence, StringComparison.Ordinal)) { ErrorText = sentence; OnChanged(nameof(ErrorText)); OnChanged(nameof(HasError)); } }
    internal void RefreshLock() => OnChanged(nameof(CanTick));
}
