namespace Aw.Sindri.Features.Scrub;

/// <summary>One ref of a push, as a pre-push hook learns it: the commit being pushed and what the remote branch points at now.</summary>
/// <param name="Sha">The pushed commit, a full hex id.</param>
/// <param name="RemoteSha">The remote branch's commit, a full hex id, or null for a new branch.</param>
internal sealed record PushedRef(string Sha, string? RemoteSha)
{
    /// <summary>Reads '&lt;sha&gt;' or '&lt;sha&gt;:&lt;remote sha&gt;'. Only full hex ids pass, so no argument reaches git as an option or a ref name.</summary>
    /// <param name="text">The argument.</param>
    /// <returns>The ref, or null when the text is neither form or the pushed id is all zeros (a delete).</returns>
    internal static PushedRef? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Split(':');
        if (parts.Length > 2 || !Array.TrueForAll(parts, IsId) || IsZeros(parts[0]))
        {
            return null;
        }

        return new PushedRef(parts[0], parts.Length == 2 && !IsZeros(parts[1]) ? parts[1] : null);
    }

    // 40 characters for a SHA-1 repository, 64 for a SHA-256 one.
    private static bool IsId(string text) => text.Length is 40 or 64 && text.All(char.IsAsciiHexDigitLower);

    private static bool IsZeros(string id) => id.All(static c => c == '0');
}
