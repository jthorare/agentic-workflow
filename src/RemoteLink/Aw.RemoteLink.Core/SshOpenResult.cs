namespace Aw.RemoteLink.Core;

/// <summary>An open session or the failure that stopped it.</summary>
public sealed record SshOpenResult
{
    private SshOpenResult(ISshSession? session, SshOpenFailure? failure)
    {
        Session = session;
        Failure = failure;
    }

    /// <summary>Gets the open session, or null on failure. The caller owns it.</summary>
    public ISshSession? Session { get; }

    /// <summary>Gets the failure, or null on success.</summary>
    public SshOpenFailure? Failure { get; }

    /// <summary>Makes a success.</summary>
    /// <param name="session">The session.</param>
    /// <returns>The result.</returns>
    public static SshOpenResult Opened(ISshSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new SshOpenResult(session, failure: null);
    }

    /// <summary>Makes a failure.</summary>
    /// <param name="failure">The failure.</param>
    /// <returns>The result.</returns>
    public static SshOpenResult Refused(SshOpenFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return new SshOpenResult(session: null, failure);
    }
}
