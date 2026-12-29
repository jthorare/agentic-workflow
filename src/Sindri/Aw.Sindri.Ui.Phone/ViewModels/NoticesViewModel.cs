using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A switch for each computer; while the phone blocks notifications, only that and the way to Settings.</summary>
internal sealed class NoticesViewModel : ObservableObject
{
    private readonly ObservableCollection<NoticeRow> _rows = [];

    /// <summary>The screen.</summary>
    /// <param name="tryAgain">Tells the connected computer again.</param>
    /// <param name="openSettings">Opens the app's page in the phone's Settings.</param>
    /// <param name="back">What Computers does.</param>
    internal NoticesViewModel(Func<Task> tryAgain, Action openSettings, Action back)
    {
        TryAgain = new PhoneCommand(tryAgain);
        OpenSettings = new PhoneCommand(openSettings);
        Back = new PhoneCommand(back);
    }

    /// <summary>Gets a value indicating whether the phone blocks notifications.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>Gets the computers; none while the phone blocks notifications.</summary>
    public IReadOnlyList<NoticeRow> Rows => _rows;

    /// <summary>Gets a value indicating whether there is a computer to show.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>Gets a value indicating whether no computer is saved.</summary>
    public bool IsEmpty => !IsRefused && Rows.Count == 0;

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
        // A row that is shown keeps its object, also when a computer comes or goes.
        NoticeRow[] next = refused ? [] : [.. rows];
        (IsRefused, CanTryAgain) = (refused, !refused && canTryAgain);
        _rows.Follow(next, static r => r.Id.Value);
        foreach (var (kept, now) in _rows.Zip(next))
        {
            kept.Take(now);
        }

        OnChanged(nameof(HasRows));
        OnChanged(nameof(IsRefused));
        OnChanged(nameof(IsEmpty));
        OnChanged(nameof(CanTryAgain));
    }
}
