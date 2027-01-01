using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Features.SearchMemory;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features;

/// <summary>
/// Recalls scoped memory facts for a column brief over <see cref="SearchMemoryService"/>.
/// Sits beside the slices (like <see cref="WorkflowMemoryPort"/>) so <c lang="text">Features.Boards</c> never references <c lang="text">Features.SearchMemory</c> (ARCH-SLICE-001).
/// </summary>
/// <param name="search">The memory search handler.</param>
/// <param name="clock">The clock bounding recall duration so a stalled embedder never holds locks or wake delivery.</param>
/// <param name="logger">Logs when recall times out and degrades.</param>
[AwService(AwServiceLifetime.Scoped, typeof(IColumnMemoryRecall))]
internal sealed partial class ColumnMemoryRecall(SearchMemoryService search, TimeProvider clock, ILogger<ColumnMemoryRecall> logger) : IColumnMemoryRecall
{
    private const int MaxFetchLimit = 50;

    /// <summary>Maximum time spent recalling scoped memories for one column brief before degrading gracefully.</summary>
    internal static readonly TimeSpan RecallTimeout = TimeSpan.FromSeconds(3);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Column memory recall timed out after {Seconds}s with {Collected} facts collected")]
    private static partial void LogRecallTimeout(ILogger logger, double seconds, int collected);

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
        using var budget = new CancellationTokenSource(RecallTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(budget.Token, cancellationToken);
        foreach (var name in memoryNames)
        {
            var request = new SearchMemoryRequest(name, query, Level: null, fetchLimit);
            var step = await SearchOne(request, budget, linked.Token, cancellationToken).ConfigureAwait(false);
            if (step.TimedOut)
            {
                LogRecallTimeout(logger, RecallTimeout.TotalSeconds, hits.Count);
                break;
            }

            if (step.Error is { } error)
            {
                return error;
            }

            if (step.Facts is { } facts)
            {
                Collect(facts, repoTag, seen, hits);
            }
        }

        return Rank(hits, limit);
    }

    private static Result<IReadOnlyList<string>> Rank(List<(string Text, float Score, int Order)> hits, int limit) =>
        Results.Success<IReadOnlyList<string>>([.. hits
            .OrderByDescending(static h => h.Score)
            .ThenBy(static h => h.Order)
            .Take(limit)
            .Select(static h => h.Text)]);

    private async ValueTask<(IReadOnlyList<MemoryFactView>? Facts, Error? Error, bool TimedOut)> SearchOne(
        SearchMemoryRequest request,
        CancellationTokenSource budget,
        CancellationToken linkedToken,
        CancellationToken callerToken)
    {
        try
        {
            var found = await search.Handle(request, linkedToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return string.Equals(found.Error.Code, SindriErrors.MemoryNotFound.Code, StringComparison.Ordinal)
                    ? (null, null, false)
                    : (null, found.Error, false);
            }

            return (found.Value.Facts, null, false);
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested && !callerToken.IsCancellationRequested)
        {
            return (null, null, true);
        }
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
