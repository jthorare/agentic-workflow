using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// The setup card of a repo (issue 6114). It is found by a fixed key of repo and purpose, never by its title, which a person may change. A card that
/// is closed or removed gives way to the next key.
/// </summary>
internal static class SetupCards
{
    /// <summary>The most setup cards of one repo that are looked for.</summary>
    internal const int Most = 20;

    /// <summary>The key of the repo's <paramref name="number"/>th setup card, from 1.</summary>
    internal static string Key(string repo, int number) =>
        number == 1 ? "workshop-setup:" + repo : string.Create(CultureInfo.InvariantCulture, $"workshop-setup:{repo}:{number}");

    /// <summary>The id Sindri gives the card of a local key (Core's BoardCardIds).</summary>
    internal static string Id(string board, string key) => "crd_" + Hex($"{board}\nlocal\nloc_{Hex(key)}");

    /// <summary>Whether the card is one of the repo's setup cards.</summary>
    internal static bool Is(string board, string repo, string card) =>
        Enumerable.Range(1, Most).Any(n => string.Equals(Id(board, Key(repo, n)), card, StringComparison.Ordinal));

    /// <summary>The repo's setup card that is not closed, or null.</summary>
    internal static BoardCardView? Open(ComposedBoardView board, string repo) =>
        (board.Cards ?? []).FirstOrDefault(c => !IsDone(board.Board, c.Card) && Is(board.Board.Id, repo, c.Card.Id));

    /// <summary>Whether the board shows the card as over: done, finished or removed.</summary>
    internal static bool IsClosed(ComposedBoardView board, string card) =>
        (board.Cards ?? []).Any(c => Same(c.Card, card) && IsDone(board.Board, c.Card))
        || (board.Removed ?? []).Concat(board.Finished ?? []).Any(c => Same(c, card));

    /// <summary>Whether an agent was ever on the card. A card without one can be started again.</summary>
    internal static bool HasAgent(BoardCardView card) => card.HadAgent || card.Sessions is { Count: > 0 } || card.Worktrees is { Count: > 0 };

    private static bool Same(BoardCardRowView card, string id) => string.Equals(card.Id, id, StringComparison.Ordinal);

    // why: a board's last column is its done column
    private static bool IsDone(BoardRowView board, BoardCardRowView card) =>
        board.Columns is { Count: > 0 } columns && string.Equals(columns[^1], card.Column, StringComparison.OrdinalIgnoreCase);

    private static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}
