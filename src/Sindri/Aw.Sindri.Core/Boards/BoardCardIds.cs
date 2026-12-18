using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// The one id a piece of work has on a board (issue 5247): derived from the board and the work's source alone, so a retry, a second workflow, a restart and a projector rebuild
/// all name the same card. Nothing here reads a clock or makes a random id.
/// </summary>
public static class BoardCardIds
{
    private const string RecordPrefix = "linear:issue/";
    private const string LocalPrefix = "loc_";

    /// <summary>The id of the card for <paramref name="source"/> on <paramref name="board"/>.</summary>
    /// <param name="board">The board.</param>
    /// <param name="source">What the card stands for.</param>
    /// <returns>'crd_' and 32 hex digits of the SHA-256 of the board, the source's kind and its identity.</returns>
    public static BoardCardId For(BoardId board, BoardCardSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return BoardCardId.From("crd_" + Hex($"{board.Value}\n{source.Kind}\n{source.Identity}"));
    }

    /// <summary>The source of a Linear issue.</summary>
    /// <param name="issue">The issue's immutable id: its uuid, or Context's record key 'linear:issue/&lt;uuid&gt;'.</param>
    /// <param name="workspace">The workspace, for display, or null.</param>
    /// <returns>The source; null when <paramref name="issue"/> is not a uuid (an issue key like 'AW-12' is not an identity) or <paramref name="workspace"/> is over 100 characters or holds a control character.</returns>
    public static BoardCardSource? Linear(string? issue, string? workspace = null)
    {
        var text = issue?.Trim() ?? string.Empty;
        var id = text.StartsWith(RecordPrefix, StringComparison.Ordinal) ? text[RecordPrefix.Length..] : text;
        return Guid.TryParseExact(id, "D", out var uuid) && BoardCardRules.TryWorkspace(workspace, out var clean)
            ? new BoardCardSource(BoardCardSource.Linear, uuid.ToString("D", System.Globalization.CultureInfo.InvariantCulture), clean)
            : null;
    }

    /// <summary>The source of work with no ticket.</summary>
    /// <param name="key">The caller's key for the work: what it sends again on a retry.</param>
    /// <returns>The source, its id 'loc_' and 32 hex digits of the key's SHA-256.</returns>
    public static BoardCardSource Local(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new BoardCardSource(BoardCardSource.Local, LocalPrefix + Hex(key));
    }

    private static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}
