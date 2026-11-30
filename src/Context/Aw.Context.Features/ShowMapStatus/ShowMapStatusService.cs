using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Lenses;
using Aw.Context.Core.Map;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Roles;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features.ShowMapStatus;

/// <summary>The current version, its counts, its orphaned overrides and how many earlier versions are kept; a session sees its repo's scope only. With an anchor it also gives the coverage of that node's own scope, from the function the lenses use.</summary>
internal sealed class ShowMapStatusService(IGraphStore store, IScrubberFactory scrubbers) : IService<ShowMapStatusRequest, MapStatusView>
{
    public async ValueTask<Result<MapStatusView>> Handle(ShowMapStatusRequest request, CancellationToken cancellationToken)
    {
        if (MapAccess.Gate(request.Scope) is { } refused)
        {
            return refused;
        }

        var versions = await store.Versions(cancellationToken).ConfigureAwait(false);
        if (versions.IsError || versions.Value.FirstOrDefault(v => v.Status == MapVersionStatus.Current) is not { } version)
        {
            return versions.IsError ? versions.Error : ContextErrors.NoMap.With("there is no map yet (fix: sindri context map import <file>)");
        }

        var graph = await store.Read(version.Number, cancellationToken).ConfigureAwait(false);
        var overrides = await store.Overrides(cancellationToken).ConfigureAwait(false);
        var visible = graph.IsError ? graph.Error : overrides.IsError ? overrides.Error : MapAccess.View(graph.Value, overrides.Value, request.Scope, pending: false);
        if (visible.IsError)
        {
            return visible.Error;
        }

        var (shown, applied, layer) = (visible.Value.Graph, visible.Value.Applied, visible.Value.Overrides);
        var coverage = request.Anchor is { } name ? Coverage(applied, name, request.Scope) : Results.Success<LensCoverage?>(value: null);
        if (coverage.IsError)
        {
            return coverage.Error;
        }

        var retained = versions.Value.Count(v => v.Status == MapVersionStatus.Retained);
        return await Status(new StatusParts(version, retained, shown, layer, coverage.Value), request.Scope, cancellationToken).ConfigureAwait(false);
    }

    // The view of the current version as the caller reads it, with the commit of every repo it maps (issue 3308).
    private async ValueTask<Result<MapStatusView>> Status(StatusParts parts, ContextScope scope, CancellationToken cancellationToken)
    {
        var (version, retained, shown, layer, coverage) = parts;
        var heads = await store.Heads(version.Number, cancellationToken).ConfigureAwait(false);
        if (heads.IsError)
        {
            return heads.Error;
        }

        var orphaned = OverrideApplier.Apply(shown, layer).Orphaned.Count;
        return new MapStatusView(version, MapCounts.Of(shown, layer.Count), orphaned, retained, ScopedTo(scope.Caller), coverage)
        {
            RulesOlder = RulesOlder(version, scope),
            Checks = version.Checks,
            Roles = Roles(shown, version, scope),
            Heads = Heads(heads.Value, ScopedTo(scope.Caller)),
        };
    }

    // Only a map that recorded its rules can be said to differ from the running ones; one built before they were recorded says nothing here (the doctor row and the refresh handle it).
    private static bool RulesOlder(MapVersion version, ContextScope scope) =>
        version.Ruleset is { } recorded && MapRuleset.Running(scope) is { } running && !string.Equals(recorded, running, StringComparison.Ordinal);

    // The role counts of the repos the caller reads, over the map as it sees it; null (left out) when no repo configures a role or has a role-like file outside every glob (issue 1105).
    private static IReadOnlyList<RepoRoles>? Roles(GraphSnapshot shown, MapVersion version, ContextScope scope)
    {
        var own = ScopedTo(scope.Caller);
        var counted = RoleCounter.Of([.. scope.Repos.Where(r => own is null || r.Name == own)], RoleCounter.CodePaths(shown, version.Repo.Value), version.Dropped);
        return counted.Count == 0 ? null : counted;
    }

    // Every mapped repo with its commit (issue 3308), a session's own only; null (left out) when the version recorded none.
    private static IReadOnlyList<MapHead>? Heads(IReadOnlyList<MapHead> heads, ContextRepoName? own)
    {
        var shown = own is null ? heads : [.. heads.Where(h => h.Repo == own)];
        return shown.Count == 0 ? null : shown;
    }

    private static ContextRepoName? ScopedTo(ContextCaller caller) => caller.Kind == ContextCallerKind.Session ? caller.Repo : null;

    // The coverage of the anchor's own scope over the map as a caller reads it (overrides applied, a pending proposal not part of the current map): the lenses' record.
    // The scrubbers are built only here, for a read with an anchor: a refusal's choice labels and detail leave through them (#4196), and a plain status read never fails on a bad pattern setting.
    private Result<LensCoverage?> Coverage(GraphSnapshot applied, string anchor, ContextScope scope)
    {
        var built = SettingsReader.Read(scope.Settings).Bind(s => scrubbers.For(s.ExtraPatterns));
        if (built.IsError)
        {
            return built.Error;
        }

        var node = AnchorMatch.Resolve(applied, anchor, new MapText(built.Value).Anchors, scope.Repos);
        return node.IsError ? node.Error : Results.Success<LensCoverage?>(LensCoverageBuilder.ForAnchor(applied, node.Value.Key));
    }

    // What Handle has read and checked, handed to Status in one piece (AW1006: at most 5 parameters).
    private sealed record StatusParts(MapVersion Version, int Retained, GraphSnapshot Shown, IReadOnlyList<MapOverride> Layer, LensCoverage? Coverage);
}
