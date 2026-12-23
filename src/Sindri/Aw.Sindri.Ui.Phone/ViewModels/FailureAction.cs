namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a button on a failure screen does.</summary>
internal enum FailureAction
{
    /// <summary>Connects again; a computer without this phone's key goes back to the form.</summary>
    TryAgain,

    /// <summary>Opens the form with everything but the password filled in.</summary>
    EnterPassword,

    /// <summary>Opens the screen with the phone's key line.</summary>
    UseKey,

    /// <summary>Starts Sindri on the computer.</summary>
    StartSindri,

    /// <summary>Shows the old and the new fingerprint.</summary>
    CompareFingerprints,

    /// <summary>Pairs this phone again.</summary>
    PairAgain,

    /// <summary>Forget the saved identity that can't be read, compare the fingerprint again and pair.</summary>
    CheckAgain,

    /// <summary>Back to the list; nothing changes.</summary>
    DontConnect,

    /// <summary>Opens the screen that asks about the other Sindri install.</summary>
    UseNewInstall,

    /// <summary>Opens the screen that takes this phone's key off the computer.</summary>
    RemoveKey,

    /// <summary>Opens the app's page in the phone's Settings.</summary>
    OpenSettings,

    /// <summary>Copies how to install Sindri.</summary>
    CopyInstallSteps,
}
