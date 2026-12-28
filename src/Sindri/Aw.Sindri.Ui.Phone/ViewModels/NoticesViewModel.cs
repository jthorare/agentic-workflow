using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The one switch for notifications, what the phone says about it, and where each computer stands.</summary>
internal sealed class NoticesViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="actions">What its buttons do.</param>
    internal NoticesViewModel(NoticeActions actions)
    {
        Toggle = new PhoneCommand(async () =>
        {
            if (IsOn)
            {
                IsOn = false;
                await actions.TurnOff().ConfigureAwait(true);
            }
            else
            {
                var permission = await actions.TurnOn().ConfigureAwait(true);
                (IsOn, IsRefused) = (permission == NoticePermission.Allowed, permission == NoticePermission.Denied);
            }

            // Told even when nothing changed: the switch on the screen has moved and must go back.
            Told();
        });
        TryAgain = new PhoneCommand(actions.TryAgain);
        OpenSettings = new PhoneCommand(actions.OpenSettings);
        Back = new PhoneCommand(actions.Back);
    }

    /// <summary>Gets a value indicating whether notifications are on.</summary>
    public bool IsOn { get; private set; }

    /// <summary>Gets a value indicating whether the phone doesn't allow them.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>Gets the computers.</summary>
    public IReadOnlyList<NoticeRow> Rows { get; private set; } = [];

    /// <summary>Gets a value indicating whether there is a computer to show.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>Gets a value indicating whether a computer didn't get what the switch says.</summary>
    public bool CanTryAgain { get; private set; }

    /// <summary>Gets what the switch does.</summary>
    public PhoneCommand Toggle { get; }

    /// <summary>Gets what Try again does.</summary>
    public PhoneCommand TryAgain { get; }

    /// <summary>Gets what Open Settings does.</summary>
    public PhoneCommand OpenSettings { get; }

    /// <summary>Gets what Computers does.</summary>
    public PhoneCommand Back { get; }

    /// <summary>Puts in where things stand.</summary>
    /// <param name="on">Whether the person turned notifications on.</param>
    /// <param name="permission">What the phone allows.</param>
    /// <param name="rows">The computers.</param>
    /// <param name="canTryAgain">Whether a computer didn't get what the switch says.</param>
    internal void Show(bool on, NoticePermission permission, IReadOnlyList<NoticeRow> rows, bool canTryAgain = false)
    {
        (IsOn, IsRefused, Rows, CanTryAgain) = (on, permission == NoticePermission.Denied, rows, canTryAgain);
        Told();
    }

    private void Told()
    {
        OnChanged(nameof(IsOn));
        OnChanged(nameof(IsRefused));
        OnChanged(nameof(Rows));
        OnChanged(nameof(HasRows));
        OnChanged(nameof(CanTryAgain));
    }
}
