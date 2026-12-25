using System.Globalization;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Planning;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Resolution;
using Aw.Kernel;

namespace Aw.CodeIndex.Features.BuildCodeIndex;

public sealed partial class BuildCodeIndexService
{
    // Edges come from the code files and the project directories alone, so a build that changed neither keeps them: resolving reads every call of the repo (#6417).
    private async ValueTask<Result<EdgeShares>> Edges(BuildContext context, BuildPlan plan, CancellationToken cancellationToken)
    {
        var projects = ProjectManifests.Directories(context.Inventory.Files.Select(static f => f.Path));
        return await Unchanged(context, plan, projects, cancellationToken).ConfigureAwait(false)
            ? await context.Build.ReadEdgeShares(cancellationToken).ConfigureAwait(false)
            : await WriteEdges(context.Build, context.Request, projects, cancellationToken).ConfigureAwait(false);
    }

    // A resumed build may have read files that its edges don't know yet. The last published build's commit says which projects its edges were resolved with.
    private async ValueTask<bool> Unchanged(BuildContext context, BuildPlan plan, IReadOnlySet<string> projects, CancellationToken cancellationToken)
    {
        if (context.Build is not { Incremental: true, Resumed: false, Previous: { } previous } || plan.ToParse.Count > 0 || plan.ToDrop.Count > 0)
        {
            return false;
        }

        var repo = context.Request.Repo;
        var then = await snapshot.Inventory(repo, previous.Meta.Commit, repo.Settings.SnapshotLimits(), cancellationToken).ConfigureAwait(false);
        return then.IsSuccess && projects.SetEquals(ProjectManifests.Directories(then.Value.Files.Select(static f => f.Path)));
    }

    private static async ValueTask<Result<EdgeShares>> WriteEdges(IIndexBuild build, BuildCodeIndexRequest request, IReadOnlySet<string> projectDirectories, CancellationToken cancellationToken)
    {
        request.Progress.Report("resolving calls");
        var symbols = await build.ReadSymbols(cancellationToken).ConfigureAwait(false);
        if (symbols.IsError)
        {
            return symbols.Error;
        }

        var rows = new List<CallSiteRow>();
        await foreach (var row in build.ReadCallSites(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        var edges = new CallResolver(symbols.Value, projectDirectories).Resolve(rows);
        var synced = await build.SyncEdges(EdgeBasis.Syntax, edges, cancellationToken).ConfigureAwait(false);
        if (synced.IsError)
        {
            return synced.Error;
        }

        request.Progress.Report(string.Create(CultureInfo.InvariantCulture, $"calls: {synced.Value.Inserted} of {edges.Count} edges written, {synced.Value.Deleted} removed"));
        return EdgeShares.Of(edges);
    }

    /// <summary>Of the call sites, the share that resolved to nothing and the share that stayed ambiguous.</summary>
}
