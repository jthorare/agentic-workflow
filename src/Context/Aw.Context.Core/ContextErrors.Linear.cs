using Aw.Kernel;

namespace Aw.Context.Core;

/// <summary>The Linear adapter codes (SND-CONTEXT-070 to 073).</summary>
public static partial class ContextErrors
{
    /// <summary>
    /// SND-CONTEXT-070: the Linear url isn't Linear's own API host over https, or a loopback address whose token is an 'env:' or 'file:' pointer (spec §14 S-L2: the real keychain key never goes to a local listener).
    /// The message names the key path 'context.sources.linear.url' and the fix, never the token.
    /// </summary>
    public static readonly ErrorDefinition LinearUrlRefused = new("SND-CONTEXT-070", ErrorKind.Invalid, "The Linear url isn't Linear's API host, or a loopback address with an env or file token");

    /// <summary>SND-CONTEXT-071: Linear refused the key (HTTP 401 or 403, or an authentication error): it is missing, revoked or lacks read access. Fix: create a read-only personal API key and store it behind 'context.sources.linear.token'.</summary>
    public static readonly ErrorDefinition LinearKeyRefused = new("SND-CONTEXT-071", ErrorKind.Forbidden, "Linear refused the key: it is missing, revoked or can't read");

    /// <summary>SND-CONTEXT-072: Linear answered with an unexpected status or shape, or GraphQL errors on a query the adapter wrote. The query goes on without Linear (Unavailable).</summary>
    public static readonly ErrorDefinition LinearUnexpectedReply = new("SND-CONTEXT-072", ErrorKind.Unavailable, "Linear answered with an unexpected shape");

    /// <summary>SND-CONTEXT-073: Linear has no such record at the cited version: it was deleted, left the profile's teams, or changed since it was cited.</summary>
    public static readonly ErrorDefinition LinearRecordNotFound = new("SND-CONTEXT-073", ErrorKind.NotFound, "Linear has no such record at that version");
}
