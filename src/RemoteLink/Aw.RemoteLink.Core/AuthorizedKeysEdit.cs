using System.Text;
using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>
/// The text rules for the phone's line in <c>authorized_keys</c>. Every other byte of the file is kept: other keys, comments, option prefixes
/// (<c>command="..." ssh-ed25519 ...</c>), blank lines, CRLF line ends and a missing final newline. The shell scripts in
/// <see cref="AuthorizedKeysCommands"/> do the edit on the computer with the same rules; these functions define them and the tests hold both to them.
/// </summary>
public static class AuthorizedKeysEdit
{
    /// <summary>Appends the phone's line once.</summary>
    /// <param name="existingFileText">The file's text, or null when the file doesn't exist.</param>
    /// <param name="keyLine">The key: <c>&lt;algorithm&gt; &lt;base64 blob&gt;</c>, a comment after it is ignored.</param>
    /// <param name="marker">An id of this phone and computer pairing: 1 to 64 letters, digits or hyphens.</param>
    /// <returns>The new text and what happened, or the refusal for a key line or marker that fails validation.</returns>
    public static Result<AuthorizedKeysChange> Add(string? existingFileText, string keyLine, string marker)
    {
        var parts = KeyLineParts.ReadLoose(keyLine);
        if (parts.IsError || !KeyLineParts.IsMarker(marker))
        {
            return parts.IsError ? parts.Error : RemoteLinkErrors.KeyLineInvalid.With("the marker is 1 to 64 letters, digits or hyphens");
        }

        var line = $"{parts.Value.Algorithm} {parts.Value.Blob} {AuthorizedKeyLine.CommentPrefix}{marker}";
        if (existingFileText is null)
        {
            return new AuthorizedKeysChange(line + "\n", AuthorizedKeysOutcome.Added);
        }

        var lines = FileLines.Split(existingFileText);
        var known = lines.FirstOrDefault(l => HasKey(l.Content, parts.Value));
        if (known is not null)
        {
            var same = HasMarker(known.Content, marker);
            return new AuthorizedKeysChange(existingFileText, same ? AuthorizedKeysOutcome.AlreadyPresent : AuthorizedKeysOutcome.AlreadyAuthorized);
        }

        var end = FileLines.LineEnd(lines);
        var text = existingFileText.Length == 0 || existingFileText.EndsWith('\n') ? existingFileText : existingFileText + end;
        return new AuthorizedKeysChange(text + line + end, AuthorizedKeysOutcome.Added);
    }

    /// <summary>Removes the line or lines whose comment ends with <c> sindri-phone:&lt;marker&gt;</c>, exactly.</summary>
    /// <param name="existingFileText">The file's text.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The new text and what happened, or the refusal for a marker that fails validation.</returns>
    public static Result<AuthorizedKeysChange> Remove(string existingFileText, string marker)
    {
        ArgumentNullException.ThrowIfNull(existingFileText);
        if (!KeyLineParts.IsMarker(marker))
        {
            return RemoteLinkErrors.KeyLineInvalid.With("the marker is 1 to 64 letters, digits or hyphens");
        }

        var lines = FileLines.Split(existingFileText);
        var kept = lines.Where(l => !HasMarker(l.Content, marker)).ToList();
        if (kept.Count == lines.Count)
        {
            return new AuthorizedKeysChange(existingFileText, AuthorizedKeysOutcome.NothingToRemove);
        }

        var text = new StringBuilder(existingFileText.Length);
        foreach (var line in kept)
        {
            _ = text.Append(line.Content).Append(line.Terminator);
        }

        return new AuthorizedKeysChange(text.ToString(), AuthorizedKeysOutcome.Removed);
    }

    private static bool HasMarker(string content, string marker) =>
        !content.TrimStart().StartsWith('#') && content.TrimEnd().EndsWith(" " + AuthorizedKeyLine.CommentPrefix + marker, StringComparison.Ordinal);

    private static bool HasKey(string content, KeyLineParts key)
    {
        if (content.TrimStart().StartsWith('#'))
        {
            return false;
        }

        var tokens = content.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < tokens.Length; i++)
        {
            if (string.Equals(tokens[i], key.Algorithm, StringComparison.Ordinal) && string.Equals(tokens[i + 1], key.Blob, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
