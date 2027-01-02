using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A switch for each computer; while the phone blocks notifications, only that and the way to Settings.</summary>
internal sealed class NoticesViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="tryAgain">Tells the connected computer again.</param>
    /// <param name="openSettings">Opens the app's page in the phone's Settings.</param>
    /// <param name="back">What Computers does.</param>
    /// <param name="choices">Which alerts come, and what they may do. Null: all, and nothing happens on a tap.</param>
    internal NoticesViewModel(Func<Task> tryAgain, Action openSettings, Action back, NoticeChoices? choices = null)
    {
        Choices = choices ?? new NoticeChoices();
        TryAgain = new PhoneCommand(tryAgain);
        OpenSettings = new PhoneCommand(openSettings);
        Back = new PhoneCommand(back);
    }

    /// <summary>Gets which alerts come, and what they may do.</summary>
    public NoticeChoices Choices { get; }

    /// <summary>Gets a value indicating whether iOS was not asked yet what it allows.</summary>
    public bool IsLoading
    {
        get;
        internal set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether anyone can read a notification on the locked phone.</summary>
    public bool ShowsWhenLocked
    {
        get;
        internal set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether the phone blocks notifications.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>Gets the computers; none while the phone blocks notifications.</summary>
    public IReadOnlyList<NoticeRow> Rows { get; private set; } = [];

    /// <summary>Gets a value indicating whether there is a computer to show.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>Gets a value indicating whether no computer is saved.</summary>
    public bool IsEmpty => !IsLoading && !IsRefused && Rows.Count == 0;

    /// <summary>Gets a value indicating whether a computer didn't get what its switch says.</summary>
    public bool CanTryAgain { get; private set; }

    /// <summary>Gets what Try again does.</summary>
    public PhoneCommand TryAgain { get; }

    /// <summary>Gets what Open Settings does.</summary>
    public PhoneCommand OpenSettings { get; }

    /// <summary>Gets what Computers does.</summary>
    public PhoneCommand Back { get; }

    /// <summary>Puts in where things stand.</summary>
    /// <param name="refused">Whether the phone blocks notifications.</param>
    /// <param name="rows">The computers.</param>
    /// <param name="canTryAgain">Whether a computer didn't get what its switch says.</param>
    internal void Show(bool refused, IReadOnlyList<NoticeRow> rows, bool canTryAgain = false)
    {
        // A row that is shown keeps its object; the list is told only when the computers in it are others.
        NoticeRow[] next = refused ? [] : [.. rows.Select(row => Rows.FirstOrDefault(old => old.Id == row.Id)?.Take(row) ?? row)];
        (IsRefused, CanTryAgain) = (refused, !refused && canTryAgain);
        if (!next.SequenceEqual(Rows))
        {
            Rows = next;
            OnChanged(nameof(Rows));
            OnChanged(nameof(HasRows));
        }

        OnChanged(nameof(IsRefused));
        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(CanTryAgain));
    }
}
