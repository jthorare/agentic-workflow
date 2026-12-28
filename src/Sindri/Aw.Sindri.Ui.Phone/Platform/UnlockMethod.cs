namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Which check the person asked for.</summary>
public enum UnlockMethod
{
    /// <summary>Face ID or Touch ID, with the passcode behind it.</summary>
    Biometrics,

    /// <summary>The phone's passcode.</summary>
    Passcode,
}
