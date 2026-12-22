namespace Aw.RemoteLink.Core;

/// <summary>How to sign in: with the phone's key, or with a password (the transport tries 'password', then 'keyboard-interactive').</summary>
public sealed record SshSignIn
{
    private SshSignIn(IKeySigner? signer, LinkPassword? password)
    {
        Signer = signer;
        Password = password;
    }

    /// <summary>Gets the signer, when this is a key sign-in.</summary>
    public IKeySigner? Signer { get; }

    /// <summary>Gets the password, when this is a password sign-in.</summary>
    public LinkPassword? Password { get; }

    /// <summary>Signs in with a key.</summary>
    /// <param name="signer">The key.</param>
    /// <returns>The sign-in.</returns>
    public static SshSignIn WithKey(IKeySigner signer)
    {
        ArgumentNullException.ThrowIfNull(signer);
        return new SshSignIn(signer, password: null);
    }

    /// <summary>Signs in with a password.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The sign-in.</returns>
    public static SshSignIn WithPassword(LinkPassword password)
    {
        ArgumentNullException.ThrowIfNull(password);
        return new SshSignIn(signer: null, password);
    }
}
