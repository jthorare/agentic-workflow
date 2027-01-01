using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary><see cref="IWorktreeChanges"/> through git. The stamp is HEAD, the folder time and the index file time: it moves on a commit, a checkout, a staged file and a file made or removed in the root, and not on an edit inside a nested file git already tracks (the scanner re-reads every minute for that). The tree is an agent's, so every call runs hardened: no fsmonitor and no hooks path, with the system config read as for every status read.
/// The radar asks for every tree's stamp every 30 s, so git answers only when <see cref="WorktreeMarks"/> moved: two processes for each tree and tick were a large part of an idle serve (#5742).</summary>
internal sealed class GitWorktreeChanges : IWorktreeChanges
{
    private const int MaxRemembered = 1024;
    private readonly ConcurrentDictionary<string, (string Marks, string Stamp)> _stamps = new(StringComparer.Ordinal);

    public async ValueTask<string?> Fingerprint(string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        var marks = WorktreeMarks.Read(path);   // before git: a tree that moves while git answers has other marks the next time
        if (marks is not null && _stamps.TryGetValue(path, out var known) && string.Equals(known.Marks, marks, StringComparison.Ordinal))
        {
            return known.Stamp;
        }

        var stamp = await Ask(path, cancellationToken).ConfigureAwait(false);
        if (marks is not null && stamp is not null)
        {
            if (_stamps.Count >= MaxRemembered)
            {
                _stamps.Clear();   // removed trees are never asked for again; the live ones are asked once more
            }

            _stamps[path] = (marks, stamp);
        }

        return stamp;
    }

    private static async Task<string?> Ask(string path, CancellationToken cancellationToken)
    {
        var head = await Git(path, ["rev-parse", "--verify", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (head.Exit != 0)
        {
            return null;
        }

        var modified = Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path).Ticks : 0;
        var index = await IndexTicks(path, cancellationToken).ConfigureAwait(false);
        return string.Create(CultureInfo.InvariantCulture, $"{head.Output.Trim()}:{modified}:{index}");
    }

    // why: a plain 'git status' refreshes and rewrites the index, which would move the stamp (it holds the index time) and make every read cause the next one. The option is a global one, so it goes before the subcommand
    private static Task<GitRun> Git(string path, string[] args, CancellationToken cancellationToken) =>
        GitProcess.RunKeepingSystemConfig(path, ["--no-optional-locks", .. args], cancellationToken);

    // The index file moves on 'git add', a commit and a checkout. A tree with no readable index, or one git can't locate, counts as 0 and the folder time stands alone.
    private static async Task<long> IndexTicks(string path, CancellationToken cancellationToken)
    {
        var located = await Git(path, ["rev-parse", "--git-path", "index"], cancellationToken).ConfigureAwait(false);
        if (located.Exit != 0 || located.Output.Trim() is not { Length: > 0 } index)
        {
            return 0;
        }

        var full = Path.IsPathRooted(index) ? index : Path.Combine(path, index);
        return File.Exists(full) ? File.GetLastWriteTimeUtc(full).Ticks : 0;
    }

    // why: after the tree merges or rebases onto a newer main, main's files are not the tree's own; the merge base with origin's HEAD moves with it. No origin HEAD: the commit the branch started at
    private static async Task<string> StartOf(string path, string baseCommit, CancellationToken cancellationToken)
    {
        var mergeBase = await Git(path, ["merge-base", "HEAD", "origin/HEAD"], cancellationToken).ConfigureAwait(false);
        var sha = mergeBase.Output.Trim();
        return mergeBase.Exit == 0 && sha.Length == 40 && sha.All(char.IsAsciiHexDigit) ? sha : baseCommit;
    }

    public async ValueTask<Result<IReadOnlyList<string>>> Changed(string path, string baseCommit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(baseCommit);
        var start = await StartOf(path, baseCommit, cancellationToken).ConfigureAwait(false);
        var diff = await Git(path, ["diff", "--name-only", "-z", start + "...HEAD", "--"], cancellationToken).ConfigureAwait(false);
        if (diff.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git diff failed in {path}: {diff.Error.Trim()}");
        }

        var status = await Git(path, ["status", "--porcelain", "-z", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        if (status.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git status failed in {path}: {status.Error.Trim()}");
        }

        var files = new HashSet<string>(diff.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        var entries = status.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (entry.Length < 4)
            {
                continue;
            }

            _ = files.Add(entry[3..]);
            if (entry[0] is 'R' or 'C' && i + 1 < entries.Length)
            {
                _ = files.Add(entries[++i]);   // why: with -z a rename lists its old path as the next entry
            }
        }

        IReadOnlyList<string> sorted = [.. files.Order(StringComparer.Ordinal)];
        return Results.Success(sorted);
    }
}
