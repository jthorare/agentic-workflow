using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Core.Ports;

/// <summary>
/// The per-repo index files (spec §4.1). An implementation must: publish only by swapping a pointer, so a reader sees the
/// old index or the new one, never a half-written one; keep a published index immutable; leave the live index alone when a
/// build is cancelled, killed or disposed unpublished; read the pointer without following symlinks and treat anything
/// unexpected, or another schema version, as damaged; and never create a file on a read.
/// </summary>
public interface IIndexStore
{
    /// <summary>Reads the header of the live index, with no other work.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The header, or null when there is no index; SND-CODEIDX-010 when the pointer or file is damaged or of another schema.</returns>
    public ValueTask<Result<IndexHeader?>> ReadHeader(RepoName repo, CancellationToken cancellationToken);

    /// <summary>Opens the live index read-only.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reader (dispose it); SND-CODEIDX-013 when there is none, 010 when damaged.</returns>
    public ValueTask<Result<IIndexReader>> OpenRead(RepoName repo, CancellationToken cancellationToken);

    /// <summary>Starts a build file.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="incremental">True to copy the live index first; a copy that fails its integrity check starts from scratch instead (see <see cref="IIndexBuild.Incremental"/>).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The build (dispose it; disposing without <see cref="IIndexBuild.Publish"/> deletes the build file); SND-CODEIDX-001 for a bad repo name.</returns>
    public ValueTask<Result<IIndexBuild>> BeginBuild(RepoName repo, bool incremental, CancellationToken cancellationToken);

    /// <summary>
    /// Continues the repo's interrupted build (its process died, or it was kept with <see cref="IIndexBuild.Keep"/>), or starts one from a copy of the live index as
    /// <see cref="BeginBuild"/> does. An interrupted build is dropped, and a new one started, when it was read under another stamp, fails its integrity check, or holds copied
    /// rows of an index that is no longer the live one. No reader ever sees an interrupted build.
    /// </summary>
    /// <param name="repo">The repo.</param>
    /// <param name="stamp">The structure stamp the build reads files under.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The build (dispose it); <see cref="IIndexBuild.Resumed"/> says which one it is.</returns>
    public ValueTask<Result<IIndexBuild>> ResumeOrBegin(RepoName repo, string stamp, CancellationToken cancellationToken);

    /// <summary>Opens the vectors the repo's embed runs made and have not published yet.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The stage (dispose it); SND-CODEIDX-016 at once when another run has it.</returns>
    public ValueTask<Result<IVectorStage>> OpenVectorStage(RepoName repo, CancellationToken cancellationToken);

    /// <summary>Deletes superseded files and leftovers (matching exactly the index file pattern) that no pointer names, that are not the running or the interrupted build's file and that are older than 10 minutes.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Sweep(RepoName repo, CancellationToken cancellationToken);
}
