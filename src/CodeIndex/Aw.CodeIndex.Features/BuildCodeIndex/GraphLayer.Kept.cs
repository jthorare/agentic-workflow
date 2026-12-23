using System.Security.Cryptography;
using System.Text;
using Aw.CodeIndex.Core.Graph;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.Kernel;

namespace Aw.CodeIndex.Features.BuildCodeIndex;

public sealed partial class GraphLayer
{
    /// <summary>
    /// The graph layer (spec §5.5, §5.7): graphify on the snapshot's code files that no parser covers (#5981), its nodes stored as graph symbols and its call edges merged
    /// as 'graphify' edges. A file a parser covers is never given to the tool: its symbols and calls are the parser's. With no such file the layer is ok with nothing to index, and the tool never runs.
    /// The tool runs again only when one of its files, or the tool, changed: the layer's stamp names both. A tool that is missing, unsandboxed, off the pin or failed leaves the layer unavailable
    /// with its code and no stale edge; one that timed out leaves the last good graph in place; only a failure of the index file itself fails the build.
    /// </summary>
    /// <param name="build">The build file.</param>
    /// <param name="request">The build request.</param>
    /// <param name="code">The snapshot's code files.</param>
    /// <param name="rewritten">The files the structure step wrote in this build: one of them that is the graph's has lost its graph symbols.</param>
    /// <param name="cancellationToken">Cancels the layer.</param>
    /// <returns>The layer's row for the caller to record; an error only when the index file cannot be written.</returns>
    public async ValueTask<Result<LayerRecord>> Run(IIndexBuild build, BuildCodeIndexRequest request, IReadOnlyList<SnapshotFile> code, IReadOnlyList<SnapshotFile> rewritten, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(rewritten);
        if (graph is null || !request.Repo.Settings.Graph.Enabled)
        {
            return await Off(build, request, code, cancellationToken).ConfigureAwait(false);
        }

        var scope = await Scope(build, request, code, graph.Pin, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var kept = await Kept(build, request, scope.Value, rewritten, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        if (kept.Value is { } row)
        {
            request.Progress.Report("graph: no file outside the parsers changed, kept");
            return row;
        }

        return await RunTool(build, request, code, scope.Value, cancellationToken).ConfigureAwait(false);
    }

    // The tool's files are the code files no parser stored; GraphMerge's own rule picks them, through a plan of an empty graph. The stamp is the tool's pin and a hash of
    // those files' paths and blobs, so the same stamp means the same tool read the same input.
    private static async ValueTask<Result<GraphScope>> Scope(IIndexBuild build, BuildCodeIndexRequest request, IReadOnlyList<SnapshotFile> code, string pin, CancellationToken cancellationToken)
    {
        var cover = await Cover(build, cancellationToken).ConfigureAwait(false);
        if (cover.IsError)
        {
            return cover.Error;
        }

        var owned = GraphMerge.Plan(request.Repo.Name, new GraphSnapshot([], []), code, cover.Value).Files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        List<SnapshotFile> files = [.. code.Where(f => owned.Contains(f.Path)).OrderBy(f => f.Path, StringComparer.Ordinal)];
        var text = new StringBuilder(pin).Append('\n');
        foreach (var file in files)
        {
            _ = text.Append(file.Path).Append('\n').Append(file.Blob).Append('\n');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
        return new GraphScope(files, $"{pin}:{Convert.ToHexStringLower(hash.AsSpan(0, 8))}");
    }

    // The stored graph's row when a run would store the same rows again, else null. The row must be ok and carry this stamp: a layer that was unavailable, disabled, built by
    // another tool or from other files (an index from before #5981 is stamped with a commit or the bare pin) runs, and the run replaces every graph row. A graph file the structure step
    // wrote again has lost its graph symbols (a new structure stamp parses every file), so it runs too. With embeddings on, so does a graph file whose symbol has neither text nor
    // vector: only a run gives it its text (ChangedFiles).
    private static async ValueTask<Result<LayerRecord?>> Kept(IIndexBuild build, BuildCodeIndexRequest request, GraphScope scope, IReadOnlyList<SnapshotFile> rewritten, CancellationToken cancellationToken)
    {
        if (build.Previous?.Layers.FirstOrDefault(l => l.Layer == LayerName.Graph) is not { State: LayerState.Ok } row
            || !string.Equals(row.Stamp, scope.Stamp, StringComparison.Ordinal))
        {
            return (LayerRecord?)null;
        }

        var owned = scope.Files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        if (rewritten.Any(f => owned.Contains(f.Path)))
        {
            return (LayerRecord?)null;
        }

        if (!request.Repo.Settings.Embeddings.Enabled)
        {
            return row;
        }

        var pending = await build.FilesWithoutBodiesOrVectors(cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        return pending.Value.Any(p => owned.Contains(p)) ? null : row;
    }

    /// <summary>What a run reads and how its result is named: the files no parser covers, in path order, and the layer's stamp for them.</summary>
    private sealed record GraphScope(IReadOnlyList<SnapshotFile> Files, string Stamp);
}
