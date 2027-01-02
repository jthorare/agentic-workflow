using System.Collections.Concurrent;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What this process knows of the default boards (issue 5044), one per process: each profile checkout's 'owner/name' (git is asked once per checkout; a checkout with no usable origin
/// is asked again after 30 seconds), and the boards recorded in the ledger that the views don't hold yet, so a read just after the first one still shows them.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class DefaultBoardsSeen
{
    private static readonly TimeSpan _askAgain = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, (string? Repo, DateTimeOffset Until)> _repos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, BoardRow> _waiting = new(StringComparer.Ordinal);

    /// <summary>What is known of <paramref name="checkout"/>'s origin at <paramref name="now"/>.</summary>
    /// <param name="checkout">The checkout's path.</param>
    /// <param name="now">The read time.</param>
    /// <param name="repo">Its 'owner/name', or null when it has no usable origin.</param>
    /// <returns>False when git must be asked.</returns>
    internal bool Knows(string checkout, DateTimeOffset now, out string? repo)
    {
        var known = _repos.TryGetValue(checkout, out var kept) && now < kept.Until;
        repo = known ? kept.Repo : null;
        return known;
    }

    /// <summary>Remembers <paramref name="checkout"/>'s 'owner/name' for good, or that it had none at <paramref name="now"/>.</summary>
    /// <param name="checkout">The checkout's path.</param>
    /// <param name="repo">Its 'owner/name', or null.</param>
    /// <param name="now">The read time.</param>
    internal void Learn(string checkout, string? repo, DateTimeOffset now) => _repos[checkout] = (repo, repo is null ? now + _askAgain : DateTimeOffset.MaxValue);

    /// <summary>Keeps a recorded board until the views hold it.</summary>
    /// <param name="board">The board, as the views will hold it.</param>
    internal void Wait(BoardRow board) => _ = _waiting.TryAdd(board.Id.Value, board);

    /// <summary>The recorded boards the views don't hold yet; one the views hold now is forgotten.</summary>
    /// <param name="held">The boards of the views.</param>
    /// <returns>The boards to add to a read.</returns>
    internal IReadOnlyList<BoardRow> Waiting(IReadOnlyList<BoardRow> held)
    {
        foreach (var board in held)
        {
            _ = _waiting.TryRemove(board.Id.Value, out _);
        }

        return [.. _waiting.Values];
    }
}
