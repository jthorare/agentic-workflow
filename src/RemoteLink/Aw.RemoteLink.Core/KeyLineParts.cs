using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>An <c>authorized_keys</c> line the phone writes or finds: <c>&lt;algorithm&gt; &lt;base64 blob&gt; [sindri-phone:&lt;marker&gt;]</c>.</summary>
/// <param name="Algorithm">The key algorithm, letters, digits and <c>@._-</c>.</param>
/// <param name="Blob">The base64 of the public key blob.</param>
/// <param name="Marker">The marker after <c>sindri-phone:</c>, or null when the line has no such comment.</param>
internal sealed record KeyLineParts(string Algorithm, string Blob, string? Marker)
{
    private static readonly char[] _gaps = [' ', '\t'];

    /// <summary>Reads the first two tokens of a line, however many more it has (a comment, or in a file other text).</summary>
    /// <param name="line">The line.</param>
    /// <returns>The parts, or the refusal.</returns>
    internal static Result<KeyLineParts> ReadLoose(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var tokens = line.Split(_gaps, StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length >= 2 && IsAlgorithm(tokens[0]) && IsBlob(tokens[1])
            ? new KeyLineParts(tokens[0], tokens[1], null)
            : RemoteLinkErrors.KeyLineInvalid.With("a key line is '<algorithm> <base64 key>'");
    }

    /// <summary>Reads exactly the line the phone writes: three tokens, the last one <c>sindri-phone:&lt;marker&gt;</c>.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The parts, or the refusal.</returns>
    internal static Result<KeyLineParts> ReadStrict(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var tokens = line.Split(' ');
        return tokens.Length == 3 && IsAlgorithm(tokens[0]) && IsBlob(tokens[1]) && tokens[2].StartsWith(AuthorizedKeyLine.CommentPrefix, StringComparison.Ordinal)
            && IsMarker(tokens[2][AuthorizedKeyLine.CommentPrefix.Length..])
            ? new KeyLineParts(tokens[0], tokens[1], tokens[2][AuthorizedKeyLine.CommentPrefix.Length..])
            : RemoteLinkErrors.KeyLineInvalid.With("a key line is '<algorithm> <base64 key> sindri-phone:<marker>' with nothing else");
    }

    /// <summary>Whether text is a marker: 1 to 64 letters, digits or hyphens.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True for a marker.</returns>
    internal static bool IsMarker(string? text) => text is { Length: > 0 and <= 64 } && text.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static bool IsAlgorithm(string text) => text.Length is > 0 and <= 64 && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '@' or '.' or '_' or '-');

    private static bool IsBlob(string text) => text.Length is > 0 and <= 4096 && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=');
}
