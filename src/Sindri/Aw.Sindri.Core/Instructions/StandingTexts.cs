using System.Security.Cryptography;
using System.Text;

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

    /// <summary>Lowercase hex SHA-256 of <paramref name="text"/>, used for optimistic concurrency on standing instructions edits.</summary>
    /// <param name="text">The stored text.</param>
    /// <returns>The 64-character lowercase hex digest.</returns>
    public static string Sha256(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>Adds the texts after <paramref name="message"/>, the general one first, so where the two disagree the board's comes last.</summary>
    /// <param name="message">What Sindri itself tells the agent.</param>
    /// <returns>The message with the owner's section after it, or <paramref name="message"/> unchanged when both texts are empty.</returns>
    public string Appended(string message) => All.Length == 0 && Board.Length == 0
        ? message
        : message + Heading + Paragraph(All) + Paragraph(Board);

    private static string Paragraph(string text) => text.Length == 0 ? string.Empty : "\n" + text + "\n";
}
