using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Features.Boards;

/// <summary>Joins Linear project grouping onto a composed board from stored Context data only; makes no call to Linear (issue 5253).</summary>
internal sealed class BoardProjectGroupsReader(IApprovedProfile approvals, IContextEngine engine, IProjectFacts projects, ICallerContextAccessor callers, TimeProvider clock)
{
    internal async ValueTask<ComposedBoard> Join(ComposedBoard board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        var cardProjects = new Dictionary<BoardCardId, string>();
        if (await approvals.ForRead(cancellationToken).ConfigureAwait(false) is { IsError: false, Value: { } loaded })
        {
            var scope = ScopeOf(loaded);
            foreach (var card in board.Cards.Select(static c => c.Card).Concat(board.Finished ?? []))
            {
                if (await ProjectKeyOf(card, scope, cancellationToken).ConfigureAwait(false) is { } key)
                {
                    cardProjects[card.Id] = key;
                }
            }
        }

        var facts = cardProjects.Count > 0 && await projects.Read([.. cardProjects.Values.Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false) is { IsError: false, Value: var snap }
            ? snap.Catalog.Concat(snap.Projects).GroupBy(static f => f.Key, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal)
            : new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal);
        return BoardProjectGrouper.Apply(board, cardProjects, facts, await ReadFreshness(cancellationToken).ConfigureAwait(false), clock.GetUtcNow());
    }

    private async ValueTask<string?> ProjectKeyOf(BoardCardRow card, ContextScope scope, CancellationToken cancellationToken)
    {
        if (card.Source is { } src && string.Equals(src.Kind, BoardCardSource.Linear, StringComparison.Ordinal) && RecordKey.TryFrom("linear:issue/" + src.Identity, out var rk) && await engine.IssueGet(rk, scope, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: { } stored })
        {
            return stored.Fields.ProjectId is { } pid ? DefaultBoard.LinearProjectPrefix + pid.Value : null;
        }

        return await ProjectKeyByIssueKey(card.IssueKey, scope, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<string?> ProjectKeyByIssueKey(string? issueKey, ContextScope scope, CancellationToken cancellationToken) =>
        issueKey is { Length: > 0 } key && LinearIssueKey.Parse(key.Trim()) is { IsError: false, Value: var parsed } && await engine.IssueGet(parsed, scope, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: { Removed: false, Issue.Fields.ProjectId: { } id } }
            ? DefaultBoard.LinearProjectPrefix + id.Value
            : null;

    private async ValueTask<ProjectSourceFreshness?> ReadFreshness(CancellationToken cancellationToken)
    {
        if (await projects.Freshness(cancellationToken).ConfigureAwait(false) is not { IsError: false, Value: var rows })
        {
            return null;
        }

        var proj = rows.FirstOrDefault(static f => string.Equals(f.Source, "linear-projects", StringComparison.Ordinal));
        var issues = rows.FirstOrDefault(static f => string.Equals(f.Source, "linear", StringComparison.Ordinal));
        return proj is null ? issues : Bad(proj) || issues is null ? proj : Bad(issues) ? issues : proj.LastSync is { } p && issues.LastSync is { } i && i < p ? proj with { LastSync = i } : proj;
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
