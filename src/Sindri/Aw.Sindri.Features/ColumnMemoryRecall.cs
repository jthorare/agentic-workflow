using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Features.SearchMemory;

namespace Aw.Sindri.Features;

/// <summary>
/// Recalls scoped memory facts for a column brief over <see cref="SearchMemoryService"/>.
/// Sits beside the slices (like <see cref="WorkflowMemoryPort"/>) so <c lang="text">Features.Boards</c> never references <c lang="text">Features.SearchMemory</c> (ARCH-SLICE-001).
/// </summary>
/// <param name="search">The memory search handler.</param>
internal sealed class ColumnMemoryRecall(SearchMemoryService search) : IColumnMemoryRecall
{
    private const int MaxFetchLimit = 50;

    public async ValueTask<Result<IReadOnlyList<string>>> Recall(
        IReadOnlyList<string> memoryNames,
        string query,
        string? repo,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(memoryNames);
        ArgumentNullException.ThrowIfNull(query);
        if (memoryNames.Count == 0 || limit <= 0)
        {
            return Results.Success<IReadOnlyList<string>>([]);
        }

        var repoTag = string.IsNullOrWhiteSpace(repo) ? null : repo.Trim().ToLowerInvariant();
        var fetchLimit = repoTag is null ? Math.Min(limit, MaxFetchLimit) : MaxFetchLimit;
        List<(string Text, float Score, int Order)> hits = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (var name in memoryNames)
        {
            var found = await search.Handle(new SearchMemoryRequest(name, query, Level: null, fetchLimit), cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                if (string.Equals(found.Error.Code, SindriErrors.MemoryNotFound.Code, StringComparison.Ordinal))
                {
                    continue;
                }

                return found.Error;
            }

            Collect(found.Value.Facts, repoTag, seen, hits);
        }

        return Results.Success<IReadOnlyList<string>>([.. hits
            .OrderByDescending(static h => h.Score)
            .ThenBy(static h => h.Order)
            .Take(limit)
            .Select(static h => h.Text)]);
    }

    private static void Collect(
        IReadOnlyList<MemoryFactView> facts,
        string? repoTag,
        HashSet<string> seen,
        List<(string Text, float Score, int Order)> hits)
    {
        foreach (var fact in facts)
        {
            if (MatchesRepo(fact.Tags, repoTag) && seen.Add(fact.Key))
            {
                hits.Add((fact.Text, fact.Score ?? 0f, hits.Count));
            }
        }
    }

    private static bool MatchesRepo(IReadOnlyList<string> tags, string? repoTag)
    {
        if (repoTag is null || tags.Count == 0)
        {
            return true;
        }

        var prefixed = "repo:" + repoTag;
        return tags.Any(t => string.Equals(t, repoTag, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t, prefixed, StringComparison.OrdinalIgnoreCase));
    }
}
