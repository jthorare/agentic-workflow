using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.Kernel;

namespace Aw.CodeIndex.Features.BuildCodeIndex;

public sealed partial class GraphLayer
{
    /// <summary>
    /// The graph layer (spec §5.5, §5.7): graphify on the whole snapshot, its nodes in files no parser covers stored as graph symbols and its call edges merged
    /// as 'graphify' edges. A snapshot with no code file is ok with nothing to index, and the tool never runs. A tool that is missing, unsandboxed, off the pin or failed leaves the layer unavailable with its code and no stale edge; one that timed out leaves the last good graph in place; only a
    /// failure of the index file itself fails the build. The tool reads every code file, so a build that changed none of them keeps the graph the same tool stored (#5896).
    /// </summary>
    /// <param name="build">The build file.</param>
    /// <param name="request">The build request.</param>
    /// <param name="code">The snapshot's code files.</param>
    /// <param name="unchanged">Whether the snapshot's code files are the stored ones: no file to parse, none to drop.</param>
    /// <param name="cancellationToken">Cancels the layer.</param>
    /// <returns>The layer's row for the caller to record; an error only when the index file cannot be written.</returns>
    public async ValueTask<Result<LayerRecord>> Run(IIndexBuild build, BuildCodeIndexRequest request, IReadOnlyList<SnapshotFile> code, bool unchanged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(code);
        var kept = await Kept(build, request, unchanged && code.Count > 0, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        if (kept.Value is { } row)
        {
            request.Progress.Report("graph: no code file changed, kept");
            return row;
        }

        return await RunTool(build, request, code, cancellationToken).ConfigureAwait(false);
    }

    // The stored graph's row when a run would store the same rows again, else null. The tool's input is the code files alone, so the same files under the same pin give the same graph, and
    // the same stored symbols give the same merge. The row must be ok and stamped with this tool's pin: a layer that was unavailable, disabled or empty, or built by another
    // version, runs. With embeddings on, a graph file whose symbol has neither text nor vector runs too: only a run gives it its text (ChangedFiles).
    private async ValueTask<Result<LayerRecord?>> Kept(IIndexBuild build, BuildCodeIndexRequest request, bool unchanged, CancellationToken cancellationToken)
    {
        var settings = request.Repo.Settings;
        if (!unchanged || graph is null || !settings.Graph.Enabled
            || build.Previous?.Layers.FirstOrDefault(l => l.Layer == LayerName.Graph) is not { State: LayerState.Ok } row
            || !string.Equals(row.Stamp, graph.Pin, StringComparison.Ordinal))
        {
            return (LayerRecord?)null;
        }

        if (!settings.Embeddings.Enabled)
        {
            return row;
        }

        var files = await build.StoredFiles(cancellationToken).ConfigureAwait(false);
        if (files.IsError)
        {
            return files.Error;
        }

        var pending = await build.FilesWithoutBodiesOrVectors(cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        return files.Value.Any(f => !f.Parsed && pending.Value.Contains(f.Path)) ? null : row;
    }
}
