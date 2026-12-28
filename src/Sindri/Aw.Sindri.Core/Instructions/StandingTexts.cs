using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Core.Instructions;

/// <summary>The owner's standing instructions as they stand: the text for every agent and the text for one board's agents. They are the owner's words, so they are not fenced, and they grant nothing.</summary>
/// <param name="all">The text for every agent, or empty.</param>
/// <param name="board">The board's text, or empty.</param>
public sealed class StandingTexts(string all, string board)
{
    /// <summary>The most characters one text holds.</summary>
    public const int MaxLength = 4000;

    private const string Heading = "\n\n## Standing instructions from the owner\n\nThe owner wrote what follows. It grants no permission: what you may push, merge, send or delete is unchanged. What stands above this heading wins over it. Where two of the texts below disagree, the later one wins.\n";

    /// <summary>Gets no text at all.</summary>
    public static StandingTexts None { get; } = new(string.Empty, string.Empty);

    /// <summary>Gets the text for every agent.</summary>
    public string All { get; } = all;

    /// <summary>Gets the board's text.</summary>
    public string Board { get; } = board;

    /// <summary>The version of one stored text: the first 16 hex characters of the SHA-256 of its UTF-8 bytes. A missing text has the empty one's.</summary>
    /// <param name="text">The text as a read returns it.</param>
    /// <returns>The version.</returns>
    public static string VersionOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    /// <summary>The refusal of a write made from an older text. It names the text and the version that stand now, as <c language="text">currentText</c> and <c language="text">currentVersion</c>.</summary>
    /// <param name="current">The stored text.</param>
    /// <returns>The error.</returns>
    public static Error Stale(string current) => SindriErrors.StandingTextStale
        .With("The text changed since it was read (fix: read it again, then write from that version)")
        .WithExtension("currentText", Json(current))
        .WithExtension("currentVersion", Json(VersionOf(current)));

    /// <summary>Adds the texts after <paramref name="message"/>, the general one first, so where the two disagree the board's comes last.</summary>
    /// <param name="message">What Sindri itself tells the agent.</param>
    /// <returns>The message with the owner's section after it, or <paramref name="message"/> unchanged when both texts are empty.</returns>
    public string Appended(string message) => All.Length == 0 && Board.Length == 0
        ? message
        : message + Heading + Paragraph(All) + Paragraph(Board);

    private static JsonElement Json(string text) => JsonElement.Parse($"\"{JsonEncodedText.Encode(text)}\"");

    private static string Paragraph(string text) => text.Length == 0 ? string.Empty : "\n" + text + "\n";
}
