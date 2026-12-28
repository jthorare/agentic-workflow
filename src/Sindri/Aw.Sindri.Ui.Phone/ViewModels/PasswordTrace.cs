namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the phone knows about a password that went to the computer that answers under a name.</summary>
internal enum PasswordTrace
{
    /// <summary>None went there since it last proved to be the right computer.</summary>
    None,

    /// <summary>One went to the computer that answered before; it may be another one now.</summary>
    MaybeSent,

    /// <summary>This sign-in sent it, and added this phone's key.</summary>
    Sent,
}
