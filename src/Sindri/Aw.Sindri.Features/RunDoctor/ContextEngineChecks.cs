using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Map;
using Aw.Kernel;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>
/// The context engine's doctor rows, after Sindri's own lease, ledger, profile, api and temporal: 'context:map', 'context:pages' and
/// 'context:retention' (S-3a), 'context:store' (#1953: context.db's write-ahead log against the database), 'context:publish' (F1P-c: is the map held for the code index, overdue, or answering from another commit than the index), and 'context:linear' (S-6, <see cref="LinearDoctor"/>).
/// </summary>
/// <param name="context">The context engine.</param>
/// <param name="publish">The map's publish row.</param>
/// <param name="linear">The linear check.</param>
/// <param name="codeIndex">The code index checks.</param>
/// <param name="firstMap">The 'context:map' row while no map exists (#3216).</param>
internal sealed class ContextEngineChecks(IContextEngine context, IMapPublishCheck publish, LinearDoctor linear, ICodeIndexChecks codeIndex, IFirstMapCheck firstMap)
{
    /// <summary>How long one check may take before its row says that it gave no answer.</summary>
    internal TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The checks, in the order doctor prints them.</summary>
    /// <param name="approved">The profile, or null.</param>
    /// <param name="cancellationToken">Cancels the reads and the probe.</param>
    /// <returns>The four context checks, then the code index's.</returns>
    internal ValueTask<DoctorCheck[]> Check(LoadedProfile? approved, CancellationToken cancellationToken) => Check(approved, new DoctorPartsOptions(), cancellationToken);

    /// <summary>The checks, read side by side: three of them read the whole map, and in a row they took over a minute on a busy computer (issue 6585).</summary>
    /// <param name="approved">The profile, or null.</param>
    /// <param name="options">Where each row and each part's time go.</param>
    /// <param name="cancellationToken">Cancels the reads and the probe.</param>
    /// <returns>The context checks, then the code index's, in the order doctor prints them.</returns>
    internal ValueTask<DoctorCheck[]> Check(LoadedProfile? approved, DoctorPartsOptions options, CancellationToken cancellationToken)
    {
        var scope = ScopeOf(approved);
        DoctorPart[] parts =
        [
            new("context:map", async ct => [await Map(approved, scope, ct).ConfigureAwait(false)]),
            new("context:pages", async ct => [Line("context:pages", await context.CheckPages(scope, ct).ConfigureAwait(false))]),
            new("context:roles", async ct => [await Roles(scope, ct).ConfigureAwait(false)]),
            new("context:retention", async ct => [Line("context:retention", await context.CheckRetention(ct).ConfigureAwait(false))]),
            new("context:store", async ct => [Line("context:store", await context.CheckStore(ct).ConfigureAwait(false))]),
            new("context:publish", async ct => [await publish.Check(approved, ct).ConfigureAwait(false)]),
            new("context:linear", async ct => [await linear.Check(approved, ct).ConfigureAwait(false)]),
            new("code-index", ct => codeIndex.Check(approved, ct)),
        ];
        return DoctorParts.Run(parts, Limit, options, cancellationToken);
    }

    // why: with no map yet the engine only knows there is none; Sindri's jobs say what it waits on, and importing a file is the wrong fix on a first run (#3216)
    private async ValueTask<DoctorCheck> Map(LoadedProfile? approved, ContextScope? scope, CancellationToken cancellationToken)
    {
        var health = await context.CheckMap(scope, cancellationToken).ConfigureAwait(false);
        return !health.IsError && string.Equals(health.Value.Detail, MapHealth.NoMapDetail, StringComparison.Ordinal)
            ? await firstMap.Check(approved, cancellationToken).ConfigureAwait(false)
            : Line("context:map", health);
    }

    // 'context:roles' (issue 1105): read from the map status, so it counts what status counts; nothing to say without a profile or a map.
    private async ValueTask<DoctorCheck> Roles(ContextScope? scope, CancellationToken cancellationToken)
    {
        if (scope is null)
        {
            return new DoctorCheck("context:roles", CheckState.Ok, "not configured: no profile", Fix: null);
        }

        var status = await context.MapStatus(anchor: null, scope, cancellationToken).ConfigureAwait(false);
        return status.IsError && string.Equals(status.Error.Code, ContextErrors.NoMap.Code, StringComparison.Ordinal)
            ? new DoctorCheck("context:roles", CheckState.Ok, "no map yet", Fix: null)
            : status.IsError ? Line("context:roles", status.Error) : Line("context:roles", RoleHealth.Check(status.Value.Roles ?? []));
    }

    // The profile's scope as a service reads it (the deny globs and the pages apply); null while no profile yet. Each slice maps the profile itself (AW1003).
    private static ContextScope? ScopeOf(LoadedProfile? approved) => approved is null
        ? null
        : new ContextScope(approved.Profile.Context, ScopeRules.Usable([.. (approved.Profile.Repos ?? []).Select(r => new ProfileRepoEntry(r.Name, r.Path, RepoDenyGlobs.For(approved.Profile, r), [.. RepoConcepts.For(approved.Profile, r).Select(c => ConceptPin.Of(c.Id is { } id ? ConceptId.From(id.Value) : null, c.Name, c.Summary, c.Features, c.Paths).Declaring(c.DependsOn, c.Owns).WithAliases(c.Aliases))], DemotePaths: RepoDemoteGlobs.For(approved.Profile, r)) { Roles = RepoRoleSets.For(approved.Profile, r) is { } sets ? [.. sets.Select(x => new RepoRole(x.Name, x.Demoted, x.Globs))] : null, Pages = Pages(approved.Profile, r), LivingDocs = RepoLivingDocs.For(approved.Profile) })]), new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));

    // The pages of 'index.pages' as page pins, the way the context calls read them: an id the profile leaves out is the name's slug (a clash takes '-2', '-3'), and the first 200 pages, 40 actions and 20 concepts are read.
    private static List<PagePin> Pages(SindriProfile profile, RepoEntry repo)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        return [.. RepoPages.For(profile, repo).Take(PageRules.MaxPages).Select(page => Page(page, taken))];
    }

    private static PagePin Page(PageSettings page, HashSet<string> taken)
    {
        var name = page.Name ?? string.Empty;
        var actionIds = new HashSet<string>(StringComparer.Ordinal);
        return new PagePin(
            PageId.From(PageSlugs.Unique(page.Id is { } id && PageId.TryFrom(id.Value, out _) ? id.Value : PageSlugs.Of(name), taken)),
            name,
            page.Repo is { } written && ContextRepoName.TryFrom(written, out var repoName) ? repoName : null,
            page.Surface,
            [.. (page.Actions ?? []).Take(PageRules.MaxActions).Select(a => Action(a, actionIds))]);
    }

    private static PageActionPin Action(PageActionSettings action, HashSet<string> taken) => new(
        PageActionId.From(PageSlugs.Unique(action.Id is { } id && PageActionId.TryFrom(id.Value, out _) ? id.Value : PageSlugs.Of(action.Name), taken)),
        action.Name ?? string.Empty,
        action.Action,
        [.. (action.Concepts ?? []).Take(PageRules.MaxConcepts)]);

    private static DoctorCheck Line(string name, Result<MapHealth> health) => health.IsError
        ? new DoctorCheck(name, CheckState.Fail, $"{health.Error.Code}: {health.Error.Message}", DoctorRules.ContextFix)
        : new DoctorCheck(health.Value.Name, health.Value.State switch
        {
            MapHealthState.Ok => CheckState.Ok,
            MapHealthState.Warn => CheckState.Warn,
            MapHealthState.Fail => CheckState.Fail,
            _ => CheckState.Fail,
        }, health.Value.Detail, health.Value.Fix);
}
