using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using ContextRecordKey = Aw.Context.Core.Sources.RecordKey;

namespace Aw.Sindri.Features.Boards;

/// <summary>Joins Linear project grouping onto a composed board from stored Context data only; makes no call to Linear (issue 5253).</summary>
internal sealed class BoardProjectGroupsReader(IApprovedProfile approvals, IContextEngine engine, IProjectFacts projects, ICallerContextAccessor callers, TimeProvider clock)
{
    internal async ValueTask<ComposedBoard> Join(ComposedBoard board, BoardPullReads pulls, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        var (cardProjects, cardsRead) = await CardProjects(board, cancellationToken).ConfigureAwait(false);
        var (facts, factsRead) = await Facts(cardProjects, cancellationToken).ConfigureAwait(false);
        var (freshness, freshnessRead) = await ReadFreshness(cancellationToken).ConfigureAwait(false);
        var counted = board with { FinishedMerged = await Merged(board.Finished ?? [], pulls, cancellationToken).ConfigureAwait(false) };
        var grouped = BoardProjectGrouper.Apply(counted, cardProjects, facts, freshness, clock.GetUtcNow());

        // why: a card whose project couldn't be read lands in Ungrouped, which alone reads as "this card has no project"
        return cardsRead && factsRead && freshnessRead
            ? grouped
            : grouped with { ProjectGroups = grouped.ProjectGroups! with { Stale = true, StaleReason = "Linear project data could not be read" } };
    }

    private static async ValueTask<IReadOnlySet<BoardCardId>> Merged(IReadOnlyList<BoardCardRow> finished, BoardPullReads pulls, CancellationToken cancellationToken)
    {
        var prs = finished.Select(static c => c.PrimaryPr).OfType<string>().Select(Key).Distinct(StringComparer.Ordinal).ToList();
        var closed = await pulls.Closed(prs, cancellationToken).ConfigureAwait(false);
        return finished.Where(c => c.PrimaryPr is { } pr && closed.TryGetValue(Key(pr), out var pull) && pull.Merged).Select(static c => c.Id).ToHashSet();
    }

    private static string Key(string pr) => BoardPr.TryParse(pr, out var repo, out var number) ? BoardPr.Format(repo, number) : pr;

    private async ValueTask<(Dictionary<BoardCardId, string> Projects, bool Read)> CardProjects(ComposedBoard board, CancellationToken cancellationToken)
    {
        var projectsByCard = new Dictionary<BoardCardId, string>();
        if (await approvals.ForRead(cancellationToken).ConfigureAwait(false) is not { IsError: false, Value: { } loaded })
        {
            return (projectsByCard, false);
        }

        var scope = ScopeOf(loaded);
        var read = true;
        foreach (var card in board.Cards.Select(static c => c.Card).Concat(board.Finished ?? []))
        {
            var key = await ProjectKeyOf(card, scope, cancellationToken).ConfigureAwait(false);
            read &= key.IsSuccess;
            if (key is { IsError: false, Value: { } found })
            {
                projectsByCard[card.Id] = found;
            }
        }

        return (projectsByCard, read);
    }

    private async ValueTask<(Dictionary<string, LinearProjectFact> Facts, bool Read)> Facts(Dictionary<BoardCardId, string> cardProjects, CancellationToken cancellationToken)
    {
        var none = new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal);
        if (cardProjects.Count == 0)
        {
            return (none, true);
        }

        var snapshot = await projects.Read([.. cardProjects.Values.Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        return snapshot.IsError
            ? (none, false)
            : (snapshot.Value.Catalog.Concat(snapshot.Value.Projects).GroupBy(static f => f.Key, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal), true);
    }

    private async ValueTask<Result<string?>> ProjectKeyOf(BoardCardRow card, ContextScope scope, CancellationToken cancellationToken)
    {
        if (card.Source is { } src && string.Equals(src.Kind, BoardCardSource.Linear, StringComparison.Ordinal) && ContextRecordKey.TryFrom("linear:issue/" + src.Identity, out var rk))
        {
            var stored = await engine.IssueGet(rk, scope, cancellationToken).ConfigureAwait(false);
            if (stored.IsError)
            {
                return stored.Error;
            }

            if (stored.Value is { } row)
            {
                return Results.Success(row.Fields.ProjectId is { } pid ? DefaultBoard.LinearProjectPrefix + pid.Value : null);
            }
        }

        return await ProjectKeyByIssueKey(card.IssueKey, scope, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string?>> ProjectKeyByIssueKey(string? issueKey, ContextScope scope, CancellationToken cancellationToken)
    {
        if (issueKey is not { Length: > 0 } key || LinearIssueKey.Parse(key.Trim()) is not { IsError: false, Value: var parsed })
        {
            return Results.Success<string?>(value: null);
        }

        var found = await engine.IssueGet(parsed, scope, cancellationToken).ConfigureAwait(false);
        return found.IsError
            ? found.Error
            : Results.Success(found.Value is { Removed: false, Issue.Fields.ProjectId: { } id } ? DefaultBoard.LinearProjectPrefix + id.Value : null);
    }

    private async ValueTask<(ProjectSourceFreshness? Row, bool Read)> ReadFreshness(CancellationToken cancellationToken)
    {
        if (await projects.Freshness(cancellationToken).ConfigureAwait(false) is not { IsError: false, Value: var rows })
        {
            return (null, false);
        }

        var proj = rows.FirstOrDefault(static f => string.Equals(f.Source, "linear-projects", StringComparison.Ordinal));
        var issues = rows.FirstOrDefault(static f => string.Equals(f.Source, "linear", StringComparison.Ordinal));
        return (proj is null ? issues : Bad(proj) || issues is null ? proj : Bad(issues) ? issues : proj.LastSync is { } p && issues.LastSync is { } i && i < p ? proj with { LastSync = i } : proj, true);
    }

    private static bool Bad(ProjectSourceFreshness f) => !f.Usable || f.LastCode is { Length: > 0 };
    private ContextScope ScopeOf(LoadedProfile loaded) => new(loaded.Profile.Context, ScopeRules.Usable([.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))]), callers.Current switch
    {
        { Class: CallerClass.Human or CallerClass.RemoteHuman } => new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http),
        { Class: CallerClass.Session, IsMate: true } => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Http),
        { Class: CallerClass.Session } s => new ContextCaller(ContextCallerKind.Session, s.Repo is { } r && ContextRepoName.TryFrom(r.Value, out var name) ? name : null, ContextClient.Http),
        _ => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service),
    });
}
