using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// The rules of a board nobody set up by hand (issue 5044): the columns a new board gets, the one id the default board of a repo has, and what a board name may be.
/// The id comes from the repo's 'owner/name' alone, so two reads at once, a restart or a second checkout of the same repo all name the same board.
/// </summary>
public static class DefaultBoard
{
    /// <summary>The longest board name.</summary>
    public const int MaxName = 80;

    private const string Prefix = "repo:";

    /// <summary>Gets the columns of a new board, left to right: the two an open PR with no card lands in (<see cref="BoardPrOnlyCard.Drafts"/>, <see cref="BoardPrOnlyCard.InReview"/>) are among them.</summary>
    public static IReadOnlyList<string> Columns { get; } = ["Backlog", "To Do", "In Progress", BoardPrOnlyCard.Drafts, BoardPrOnlyCard.InReview, "Done"];

    /// <summary>The id of the default board of <paramref name="repo"/>.</summary>
    /// <param name="repo">The repo as 'owner/name'.</param>
    /// <returns>'repo:owner:name' in lower case; 'repo:' and 32 hex digits of the name's SHA-256 when that isn't a board id (a '..' in the name, or too long).</returns>
    public static BoardId IdOf(string repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var lower = repo.ToLowerInvariant();
        return BoardId.TryFrom(Prefix + lower.Replace('/', ':'), out var plain)
            ? plain
            : BoardId.From(Prefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lower)))[..32]);
    }

    /// <summary>The 'board.created' payload of the default board of <paramref name="repo"/>: named after the repo, with <see cref="Columns"/>, reading that repo's open PRs.</summary>
    /// <param name="repo">The repo as 'owner/name'.</param>
    /// <returns>The payload.</returns>
    public static BoardCreated For(string repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return new BoardCreated(IdOf(repo), Cut(repo[(repo.IndexOf('/', StringComparison.Ordinal) + 1)..]), Columns, repo);
    }

    /// <summary>A name the program made, held to <see cref="MaxName"/>: a repo name, or a typed name that scrubbing made longer.</summary>
    /// <param name="name">The name.</param>
    /// <returns>One line of at most <see cref="MaxName"/> characters; a cut name ends with '…' and never splits a surrogate pair.</returns>
    public static string Cut(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return SafeText.Line(name, MaxName);
    }

    /// <summary>Whether <paramref name="board"/> reads <paramref name="repo"/> (GitHub names ignore case); a board of every repo reads only the null repo.</summary>
    /// <param name="board">The board.</param>
    /// <param name="repo">The repo as 'owner/name', or null for every synced repo.</param>
    /// <returns>True when it does.</returns>
    public static bool Reads(BoardRow board, string? repo)
    {
        ArgumentNullException.ThrowIfNull(board);
        return string.Equals(board.Repo, repo, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The prefix of a Linear project key ('linear:project/&lt;id&gt;').</summary>
    public const string LinearProjectPrefix = "linear:project/";

    /// <summary>Extracts the Linear project key suffix from a 'linear:project/&lt;key&gt;' string when well-formed.</summary>
    /// <param name="key">The candidate key.</param>
    /// <param name="suffix">The Linear project key suffix without the prefix when valid.</param>
    /// <returns>True when <paramref name="key"/> is a valid Linear project key.</returns>
    public static bool TryLinearProjectKey(string? key, out string suffix)
    {
        var text = key?.Trim() ?? string.Empty;
        if (!text.StartsWith(LinearProjectPrefix, StringComparison.Ordinal) || text.Length <= LinearProjectPrefix.Length || text.Length > 128)
        {
            suffix = string.Empty;
            return false;
        }

        var raw = text[LinearProjectPrefix.Length..];
        if (!char.IsAsciiLetterOrDigit(raw[0]) || raw.Any(static c => !(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')))
        {
            suffix = string.Empty;
            return false;
        }

        suffix = raw;
        return true;
    }

    /// <summary>The board name in <paramref name="typed"/>.</summary>
    /// <param name="typed">What was typed.</param>
    /// <returns>The name with the outer spaces dropped; null when it is empty, longer than <see cref="MaxName"/> or holds a control character (a line break among them).</returns>
    public static string? Name(string? typed)
    {
        var name = typed?.Trim();
        return name is { Length: > 0 and <= MaxName } && !name.Any(char.IsControl) ? name : null;
    }
}
