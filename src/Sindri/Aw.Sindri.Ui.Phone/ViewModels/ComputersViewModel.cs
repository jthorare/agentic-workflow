using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The saved computers: the app's first screen.</summary>
internal sealed class ComputersViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="add">What Add computer does.</param>
    /// <param name="edited">What happens after Edit or Done: the rows are made again.</param>
    /// <param name="openLock">Opens the lock's settings.</param>
    internal ComputersViewModel(Action add, Action edited, Action openLock)
    {
        Add = new PhoneCommand(add);
        OpenLock = new PhoneCommand(openLock);
        ToggleEdit = new PhoneCommand(() =>
        {
            IsEditing = !IsEditing;
            edited();
        });
    }

    /// <summary>Gets the rows.</summary>
    public IReadOnlyList<ComputerRow> Rows
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsEmpty));
        }
    } = [];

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

    /// <summary>Gets what Add computer does.</summary>
    public PhoneCommand Add { get; }

    /// <summary>Gets what Edit and Done do.</summary>
    public PhoneCommand ToggleEdit { get; }

    /// <summary>Gets what the Lock row does.</summary>
    public PhoneCommand OpenLock { get; }

    /// <summary>Puts new rows in.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="lockLine">When the app locks.</param>
    internal void Show(IReadOnlyList<ComputerRow> rows, string lockLine)
    {
        (Rows, LockLine) = (rows, lockLine);
        if (rows.Count == 0)
        {
            IsEditing = false;
        }
    }
}
