using Aw.Context.Core.Engine;
using Aw.Kernel;

namespace Aw.Context.Core.Extract;

/// <summary>Reads a repo's files at a commit, never the working tree, so a build is the same on every machine (S-4). A missing repo or commit is SND-CONTEXT-048.</summary>
public interface IRepoReader
{
    /// <summary>The commit HEAD points at, which a build reads (never the working tree).</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The commit sha, or SND-CONTEXT-048 when the checkout can't be read.</returns>
    public ValueTask<Result<string>> Head(ContextRepo repo, CancellationToken cancellationToken);

    /// <summary>Lists the tracked files at a commit.</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The paths from the repo root, ordinal order.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> ListFiles(ContextRepo repo, string commit, CancellationToken cancellationToken);

    /// <summary>Lists the tracked files at a commit, the repo's deny globs not applied: the map build counts what its ignored roles drop with it (issue 1161), and never reads these paths. A reader that can't see the dropped paths answers like <see cref="ListFiles"/>.</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The paths from the repo root, ordinal order.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> ListTracked(ContextRepo repo, string commit, CancellationToken cancellationToken) => ListFiles(repo, commit, cancellationToken);

    /// <summary>Lists the paths deleted somewhere in the commit's history and not at the commit (a path deleted and later added back is not one), the repo's deny globs applied. A reader that can't see history answers none.</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The paths from the repo root, ordinal order.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> RemovedPaths(ContextRepo repo, string commit, CancellationToken cancellationToken) => ValueTask.FromResult(Kernel.Results.Success<IReadOnlyList<string>>([]));

    /// <summary>Gives the git blob id of each path at a commit, in one read. A path that is not a file there (missing, a directory, denied by the repo) is left out of the answer; an empty list asks git nothing.</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="paths">The paths from the repo root, '/'-separated.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The blob id of every path that is a file at the commit, by path.</returns>
    public ValueTask<Result<IReadOnlyDictionary<string, string>>> BlobIds(ContextRepo repo, string commit, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Reads one file at a commit.</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="path">The path from the repo root.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The text.</returns>
    public ValueTask<Result<string>> Read(ContextRepo repo, string commit, string path, CancellationToken cancellationToken);

    /// <summary>Lists what a repo changed from the merge base of two commits to the second (the diff shape). Commit contents are never read, only which paths changed and how.</summary>
    /// <param name="repo">The repo: its name and checkout.</param>
    /// <param name="range">The two commit shas (7 to 64 lower-case hex characters each; abbreviated ones are expanded in the answer).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The full shas, the merge base and the changed paths (a rename is a deletion plus an addition); SND-CONTEXT-110 when the clone doesn't hold a sha, 111 when the commits share no merge base, 048 when the checkout can't be read.</returns>
    public ValueTask<Result<RepoChanges>> Changes(ContextRepo repo, DiffRange range, CancellationToken cancellationToken);

    /// <summary>Reads a bounded batch in request order. Readers without bulk access use the same single-file checks.</summary>
    /// <param name="repo">The checkout.</param>
    /// <param name="commit">The pinned commit.</param>
    /// <param name="paths">Paths to read, including duplicates.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All files in order or the first failure.</returns>
    public async ValueTask<Result<IReadOnlyList<RepoFile>>> ReadBatch(ContextRepo repo, string commit, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(paths);
        var files = new List<RepoFile>(paths.Count);
        foreach (var path in paths)
        {
            var text = await Read(repo, commit, path, cancellationToken).ConfigureAwait(false);
            if (text.IsError)
            {
                return text.Error;
            }

            files.Add(new RepoFile(path, text.Value));
        }

        return Kernel.Results.Success<IReadOnlyList<RepoFile>>(files);
    }

    /// <summary>Reads many files one at a time and hands over the start of each, so the files never have to fit in memory together. Readers without bulk access use the same single-file reads.</summary>
    /// <param name="repo">The checkout.</param>
    /// <param name="commit">The pinned commit.</param>
    /// <param name="paths">Paths to read.</param>
    /// <param name="take">Gets the files, and how much of each it wants.</param>
    /// <param name="cancellationToken">Cancels the read; the files already handed over stay so.</param>
    /// <returns>Success when every path was handed over, or why the reading stopped; the paths before that were handed over.</returns>
    public async ValueTask<Result<Unit>> ReadEach(ContextRepo repo, string commit, IReadOnlyList<string> paths, FileTake take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(take);
        foreach (var path in paths)
        {
            var text = await Read(repo, commit, path, cancellationToken).ConfigureAwait(false);
            take.Take(path, text.IsError ? null : text.Value.Length > take.MaxChars ? text.Value[..take.MaxChars] : text.Value);
        }

        return Unit.Value;
    }
}
