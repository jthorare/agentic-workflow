using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The lock screen. Without its buttons it is also the cover the app switcher shows.</summary>
internal sealed class LockViewModel : ObservableObject
{
    /// <summary>The screen.</summary>
    /// <param name="check">What the phone calls its check.</param>
    /// <param name="asks">True for the lock, false for the cover.</param>
    /// <param name="unlock">Asks the owner.</param>
    internal LockViewModel(string check, bool asks, Func<UnlockMethod, Task> unlock)
    {
        (Asks, Label) = (asks, $"Unlock with {check}");
        Unlock = new PhoneCommand(() => unlock(UnlockMethod.Biometrics));
        UsePasscode = new PhoneCommand(() => unlock(UnlockMethod.Passcode));
    }

    /// <summary>Gets a value indicating whether the screen asks to unlock.</summary>
    public bool Asks { get; }

    /// <summary>Gets the main button's words.</summary>
    public string Label { get; }

    /// <summary>Gets what the main button does.</summary>
    public PhoneCommand Unlock { get; }

    /// <summary>Gets what 'Use passcode' does.</summary>
    public PhoneCommand UsePasscode { get; }
}
