using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The saved computers: the app's first screen.</summary>
internal sealed class ComputersViewModel : ObservableObject
{
    private readonly ObservableCollection<ComputerRow> _rows = [];

    /// <summary>The screen.</summary>
    /// <param name="add">What Add computer does.</param>
    /// <param name="edited">What happens after Edit or Done: the rows are made again.</param>
    /// <param name="openLock">Opens the lock's settings.</param>
    /// <param name="seenSetAside">What Got it does on the note about computers that couldn't be read.</param>
    /// <param name="openNotices">Opens the notifications page.</param>
    internal ComputersViewModel(Action add, Action edited, Action openLock, Action seenSetAside, Func<Task> openNotices)
    {
        Add = new PhoneCommand(add);
        OpenLock = new PhoneCommand(openLock);
        OpenNotices = new PhoneCommand(openNotices);
        SeenSetAside = new PhoneCommand(seenSetAside);
        ToggleEdit = new PhoneCommand(() =>
        {
            IsEditing = !IsEditing;
            edited();
        });
    }

    /// <summary>Gets the rows.</summary>
    public IReadOnlyList<ComputerRow> Rows => _rows;

    /// <summary>Gets a value indicating whether no computer is saved.</summary>
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Gets a value indicating whether a row's tap edits it.</summary>
    public bool IsEditing
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(EditLabel));
        }
    }

    /// <summary>Gets the word on the edit button.</summary>
    public string EditLabel => IsEditing ? PhoneLabels.Done : PhoneLabels.Edit;

    /// <summary>Gets when the app locks, in words.</summary>
    public string LockLine
    {
        get;
        private set => Set(ref field, value);
    } = string.Empty;

    /// <summary>Gets where notifications stand, in a word.</summary>
    public string NoticesLine
    {
        get;
        private set => Set(ref field, value);
    } = string.Empty;

    /// <summary>Gets why a tapped notification ended on the list, else empty.</summary>
    public string TapLine
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(HasTapLine));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether there is such a line.</summary>
    public bool HasTapLine => TapLine.Length > 0;

    /// <summary>Gets what is said when saved computers couldn't be read, else empty.</summary>
    public string SetAsideLine
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasSetAside));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether there is something to say about saved computers that couldn't be read.</summary>
    public bool HasSetAside => SetAsideLine.Length > 0;

    /// <summary>Gets what Got it does.</summary>
    public PhoneCommand SeenSetAside { get; }

    /// <summary>Gets what Add computer does.</summary>
    public PhoneCommand Add { get; }

    /// <summary>Gets what Edit and Done do.</summary>
    public PhoneCommand ToggleEdit { get; }

    /// <summary>Gets what the Lock row does.</summary>
    public PhoneCommand OpenLock { get; }

    /// <summary>Gets what the Notifications row does.</summary>
    public PhoneCommand OpenNotices { get; }

    /// <summary>Puts new rows in.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="lockLine">When the app locks.</param>
    /// <param name="setAside">The kept file of computers that couldn't be read, or null.</param>
    /// <param name="notices">Where notifications stand, in a word.</param>
    internal void Show(IReadOnlyList<ComputerRow> rows, string lockLine, string? setAside, string notices = "Off")
    {
        _rows.Follow(rows, static r => r.Id.Value);
        foreach (var (kept, now) in _rows.Zip(rows))
        {
            kept.Take(now);
        }

        OnChanged(nameof(IsEmpty));
        (LockLine, NoticesLine) = (lockLine, notices);
        SetAsideLine = setAside is null ? string.Empty : PhoneLabels.SetAside(setAside);
        if (rows.Count == 0)
        {
            IsEditing = false;
        }
    }
}
