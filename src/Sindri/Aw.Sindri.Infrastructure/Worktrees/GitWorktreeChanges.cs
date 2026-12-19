using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary><see cref="IWorktreeChanges"/> through git. The tree is an agent's, so every call runs hardened: no fsmonitor, no hooks path and no system config.</summary>
internal sealed class GitWorktreeChanges : IWorktreeChanges
{
    public async ValueTask<string?> Fingerprint(string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        var head = await GitProcess.Run(path, ["rev-parse", "--verify", "HEAD"], cancellationToken, hardened: true).ConfigureAwait(false);
        if (head.Exit != 0)
        {
            return null;
        }

        var modified = Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path).Ticks : 0;
        return string.Create(CultureInfo.InvariantCulture, $"{head.Output.Trim()}:{modified}");
    }

    // why: after the tree merges or rebases onto a newer main, main's files are not the tree's own; the merge base with origin's HEAD moves with it. No origin HEAD: the commit the branch started at
    private static async Task<string> StartOf(string path, string baseCommit, CancellationToken cancellationToken)
    {
        var mergeBase = await GitProcess.Run(path, ["merge-base", "HEAD", "origin/HEAD"], cancellationToken, hardened: true).ConfigureAwait(false);
        var sha = mergeBase.Output.Trim();
        return mergeBase.Exit == 0 && sha.Length == 40 && sha.All(char.IsAsciiHexDigit) ? sha : baseCommit;
    }

    public async ValueTask<Result<IReadOnlyList<string>>> Changed(string path, string baseCommit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(baseCommit);
        var start = await StartOf(path, baseCommit, cancellationToken).ConfigureAwait(false);
        var diff = await GitProcess.Run(path, ["diff", "--name-only", "-z", start + "...HEAD", "--"], cancellationToken, hardened: true).ConfigureAwait(false);
        if (diff.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git diff failed in {path}: {diff.Error.Trim()}");
        }

        var status = await GitProcess.Run(path, ["status", "--porcelain", "-z", "--untracked-files=all"], cancellationToken, hardened: true).ConfigureAwait(false);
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
