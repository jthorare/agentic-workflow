using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>Writes the one line the phone adds to the computer's <c>authorized_keys</c>.</summary>
public static class AuthorizedKeyLine
{
    /// <summary>The comment prefix that marks a line as the phone's: the line ends with <c>sindri-phone:&lt;marker&gt;</c>.</summary>
    public const string CommentPrefix = "sindri-phone:";

    /// <summary>Renders <c>&lt;algorithm&gt; &lt;base64 blob&gt; sindri-phone:&lt;marker&gt;</c>.</summary>
    /// <param name="signer">The phone's key.</param>
    /// <param name="marker">An id of this phone and computer pairing: 1 to 64 letters, digits or hyphens.</param>
    /// <returns>The line, or the refusal.</returns>
    public static Result<string> Render(IKeySigner signer, string marker)
    {
        ArgumentNullException.ThrowIfNull(signer);
        var line = $"{signer.Algorithm} {Convert.ToBase64String(signer.PublicBlob.Span)} {CommentPrefix}{marker}";
        return KeyLineParts.ReadStrict(line).IsError
            ? RemoteLinkErrors.KeyLineInvalid.With("the key or the marker is not one the phone can write into authorized_keys")
            : line;
    }
}
