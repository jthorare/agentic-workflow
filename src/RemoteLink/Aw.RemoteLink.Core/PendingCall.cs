namespace Aw.RemoteLink.Core;

/// <summary>Which call waits for the person to trust a host key.</summary>
internal enum PendingCall
{
    /// <summary>None.</summary>
    None,

    /// <summary>Connect.</summary>
    Connect,

    /// <summary>Pair again.</summary>
    PairAgain,

    /// <summary>Install key: it needs the password again, so trusting only pins the key.</summary>
    Install,
}
