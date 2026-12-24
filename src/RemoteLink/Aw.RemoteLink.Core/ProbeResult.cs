namespace Aw.RemoteLink.Core;

/// <summary>What one probe of a connected link found.</summary>
internal enum ProbeResult
{
    /// <summary>The same Sindri answered and took the credential.</summary>
    Good,

    /// <summary>Nothing answered, or an answer that doesn't end access (a 403 or a 503 included).</summary>
    Bad,

    /// <summary>Another install answers than the one the link was made for.</summary>
    ComputerChanged,

    /// <summary>The computer answered 401: it no longer knows this phone.</summary>
    AccessEnded,
}
