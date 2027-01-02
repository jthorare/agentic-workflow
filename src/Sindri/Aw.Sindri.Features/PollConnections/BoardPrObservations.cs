using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>
/// The poll groups that observe the pull requests of the repositories cards link (issue 5730). A GitHub connection observes the linked repositories it reads;
/// each repository is observed by one connection, the first by name. The groups are merged into the workflow triggers' groups, so a shared group makes no extra
/// provider call and starts no extra workflow. A linked repository no connected GitHub connection reads is logged: its changes are never seen.
/// </summary>
/// <param name="views">The boards' cards and their links.</param>
/// <param name="connections">The connections.</param>
/// <param name="pollers">One poller per preset.</param>
/// <param name="logger">Where uncovered repositories are logged.</param>
internal sealed partial class BoardPrObservations(IViewReader views, IConnectionStore connections, IEnumerable<IEventPoller> pollers, ILogger<BoardPrObservations>? logger = null)
{
    private const string Preset = "github";
    private const string Other = "other";

    private static readonly EventKind[] _kinds =
        [EventKind.GitHubPrUpdated, EventKind.GitHubPrMerged, EventKind.GitHubPrReviewSubmitted,
            EventKind.GitHubPrChecks, EventKind.GitHubPrConflict];

    /// <summary>Whether polls of a kind record changes.</summary>
    /// <param name="kind">The event kind.</param>
    /// <returns>True for the four observed kinds.</returns>
    internal static bool Observes(EventKind kind) => _kinds.Contains(kind);

    /// <summary>The record of one polled event, or null when it is no observed kind or not in a repository this group observes.</summary>
    /// <param name="polled">The event.</param>
    /// <param name="repos">The repositories the group observes, lowercase.</param>
    /// <returns>Identifiers and codes only.</returns>
    internal static BoardPrObserved? Of(PolledEvent polled, IReadOnlySet<string> repos)
    {
        var (kind, outcome) = polled.Kind == EventKind.GitHubPrMerged ? ("merged", "merged")
            : polled.Kind == EventKind.GitHubPrUpdated ? ("updated", "updated")
            : polled.Kind == EventKind.GitHubPrReviewSubmitted ? ("review", Code(polled.Fields.GetValueOrDefault("state")))
            : polled.Kind == EventKind.GitHubPrChecks ? ("checks", Code(polled.Fields.GetValueOrDefault("conclusion")))
            : polled.Kind == EventKind.GitHubPrConflict ? ("conflict", "conflicting")
            : default((string?, string));
        var text = string.Concat(polled.Fields.GetValueOrDefault("repo"), "#", polled.Fields.GetValueOrDefault("number"));
        return kind is not null && BoardPr.TryParse(text, out var repo, out var number) && repos.Contains(repo)
            ? new BoardPrObserved(repo, number, kind, polled.DeliveryKey, outcome, polled.Fields.GetValueOrDefault("headSha"))
            : null;
    }

    // why: a provider word goes into the ledger only as a short code
    private static string Code(string? word) => word is { Length: > 0 and <= 32 } && word.All(static c => char.IsAsciiLetterLower(c) || c == '_') ? word : Other;

    internal async ValueTask<Result<CollectedGroups>> Merge(IReadOnlyList<PollGroup> groups, CancellationToken cancellationToken)
    {
        var linked = await Linked(cancellationToken).ConfigureAwait(false);
        if (linked.IsError || linked.Value.Count == 0)
        {
            return linked.IsError ? linked.Error : new CollectedGroups(groups);
        }

        var covered = await Covered(linked.Value, cancellationToken).ConfigureAwait(false);
        if (covered.IsError)
        {
            return covered.Error;
        }

        var merged = groups.ToDictionary(static g => (g.Connection, g.Kind.Key));
        foreach (var (connection, repos) in covered.Value.Groups)
        {
            foreach (var kind in _kinds)
            {
                merged[(connection, kind.Key)] = merged.TryGetValue((connection, kind.Key), out var group)
                    ? group with { Observed = repos }
                    : new PollGroup(connection, kind, [], repos);
            }
        }

        return new CollectedGroups(
            [.. merged.OrderBy(static p => p.Key.Connection.ToString(), StringComparer.Ordinal).ThenBy(static p => p.Key.Key, StringComparer.Ordinal).Select(static p => p.Value)],
            Away: covered.Value.Away);
    }

    // every repository a card's primary PR or PR link names
    private async ValueTask<Result<HashSet<string>>> Linked(CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var history = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var repos = new HashSet<string>(StringComparer.Ordinal);
        // why: IsHold is true only for a line with a target, so Target is not null here
        var links = history.Value.Where(static l => l.IsHold() && string.Equals(BoardCardTarget.Kind(l.Target!), "pr", StringComparison.Ordinal))
            .Select(static l => BoardCardTarget.Reference(l.Target!));   // why: IsHold is true only for a line with a target
        foreach (var pr in cards.Value.Select(static c => c.PrimaryPr).Concat(links))
        {
            if (BoardPr.TryParse(pr, out var repo, out _))
            {
                _ = repos.Add(repo);
            }
        }

        return repos;
    }

    private async ValueTask<Result<(List<(ConnectionName Connection, IReadOnlySet<string> Repos)> Groups, IReadOnlySet<ConnectionName> Away)>> Covered(HashSet<string> linked, CancellationToken cancellationToken)
    {
        var listed = await connections.List(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var covered = new List<(ConnectionName, IReadOnlySet<string>)>();
        var left = new HashSet<string>(linked, StringComparer.Ordinal);
        var poller = pollers.FirstOrDefault(static p => string.Equals(p.Preset, Preset, StringComparison.Ordinal));
        var usable = listed.Value.Where(static c => c.Status == ConnectionStatus.Connected && string.Equals(c.Preset, Preset, StringComparison.Ordinal))
            .OrderBy(static c => c.Name.ToString(), StringComparer.Ordinal);
        if (poller is not null)
        {
            foreach (var connection in usable)
            {
                var read = await poller.Repos(connection, cancellationToken).ConfigureAwait(false);
                var mine = read.Select(static r => r.ToLowerInvariant()).Where(left.Remove).ToHashSet(StringComparer.Ordinal);
                if (mine.Count > 0)
                {
                    covered.Add((connection.Name, mine));
                }
            }
        }

        if (left.Count > 0 && logger is not null)
        {
            LogUncovered(logger, left.Count, string.Join(", ", left.Order(StringComparer.Ordinal)));
        }

        var away = listed.Value.Where(static c => c.Status != ConnectionStatus.Connected && string.Equals(c.Preset, Preset, StringComparison.Ordinal))
            .Select(static c => c.Name).ToHashSet();
        return (covered, away);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No connected GitHub connection reads {Count} linked repository(ies): {Repos}. Their pull request changes are not observed")]
    private static partial void LogUncovered(ILogger logger, int count, string repos);
}
