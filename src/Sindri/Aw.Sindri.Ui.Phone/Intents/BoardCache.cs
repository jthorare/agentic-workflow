using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>
/// In-memory cache of board names per saved computer, resolving spoken board queries via exact id, case-insensitive exact name, or unique prefix match
/// without extra network round-trips.
/// </summary>
internal sealed class BoardCache
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, IReadOnlyList<BoardSummary>> _byComputer = new(StringComparer.Ordinal);

    /// <summary>Replaces the cached boards for <paramref name="computerId"/>.</summary>
    /// <param name="computerId">The saved computer id.</param>
    /// <param name="boards">The latest board summaries.</param>
    internal void Update(string computerId, IReadOnlyList<BoardSummary> boards)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(computerId);
        ArgumentNullException.ThrowIfNull(boards);
        lock (_lock)
        {
            _byComputer[computerId] = [.. boards];
        }
    }

    /// <summary>Replaces the cached boards for <paramref name="computerId"/> from API board rows.</summary>
    /// <param name="computerId">The saved computer id.</param>
    /// <param name="boards">The boards returned by Sindri.</param>
    internal void Update(string computerId, IReadOnlyList<BoardRowView> boards) =>
        Update(computerId, [.. boards.Select(static b => new BoardSummary(b.Id, b.Name, b.AutoMove, b.Columns is { Count: > 0 } cols ? cols[0] : null))]);

    /// <summary>Attempts to retrieve cached boards for <paramref name="computerId"/>.</summary>
    /// <param name="computerId">The saved computer id.</param>
    /// <param name="boards">The cached boards when present.</param>
    /// <returns>True when boards are cached for the computer.</returns>
    internal bool TryGet(string computerId, out IReadOnlyList<BoardSummary> boards)
    {
        lock (_lock)
        {
            if (_byComputer.TryGetValue(computerId, out var cached))
            {
                boards = cached;
                return true;
            }
        }

        boards = [];
        return false;
    }

    /// <summary>Clears cached boards for one computer, or all computers when <paramref name="computerId"/> is null.</summary>
    /// <param name="computerId">The computer id to clear, or null to clear all.</param>
    internal void Invalidate(string? computerId = null)
    {
        lock (_lock)
        {
            if (computerId is null)
            {
                _byComputer.Clear();
            }
            else
            {
                _ = _byComputer.Remove(computerId);
            }
        }
    }

    /// <summary>Resolves <paramref name="query"/> against the cached boards for <paramref name="computerId"/>.</summary>
    /// <param name="computerId">The saved computer id.</param>
    /// <param name="query">The spoken board name or id.</param>
    /// <returns>The resolution result.</returns>
    internal BoardMatch Resolve(string computerId, string query) =>
        TryGet(computerId, out var boards) ? Resolve(boards, query) : new BoardMatch(BoardMatchKind.NotFound);

    /// <summary>
    /// Resolves <paramref name="query"/> against <paramref name="boards"/>: exact id match, then case-insensitive exact name match, then unique prefix match.
    /// Multiple prefix matches return <see cref="BoardMatchKind.Ambiguous"/>.
    /// </summary>
    /// <param name="boards">The available boards.</param>
    /// <param name="query">The spoken board name or id.</param>
    /// <returns>The resolution result.</returns>
    internal static BoardMatch Resolve(IReadOnlyList<BoardSummary> boards, string query)
    {
        ArgumentNullException.ThrowIfNull(boards);
        var trimmed = query?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || boards.Count == 0)
        {
            return new BoardMatch(BoardMatchKind.NotFound);
        }

        if (boards.FirstOrDefault(b => string.Equals(b.Id, trimmed, StringComparison.Ordinal)) is { } byId)
        {
            return new BoardMatch(BoardMatchKind.Matched, byId);
        }

        var exact = boards.Where(b => string.Equals(b.Name.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1)
        {
            return new BoardMatch(BoardMatchKind.Matched, exact[0]);
        }

        if (exact.Count > 1)
        {
            return new BoardMatch(BoardMatchKind.Ambiguous, Candidates: exact);
        }

        var prefix = boards.Where(b => b.Name.Trim().StartsWith(trimmed, StringComparison.OrdinalIgnoreCase)).ToList();
        return prefix.Count switch
        {
            0 => new BoardMatch(BoardMatchKind.NotFound),
            1 => new BoardMatch(BoardMatchKind.Matched, prefix[0]),
            _ => new BoardMatch(BoardMatchKind.Ambiguous, Candidates: prefix),
        };
    }
}
