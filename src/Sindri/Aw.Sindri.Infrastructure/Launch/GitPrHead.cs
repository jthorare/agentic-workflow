using System.Globalization;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary><see cref="IPrHead"/> over git: 'ls-remote' of 'refs/pull/N/head', and a fetch plus 'merge-base' and 'merge-tree' only when the head isn't the commit. Neither call moves a local branch or writes FETCH_HEAD; Fetch also updates 'origin/&lt;base&gt;'.</summary>
internal sealed class GitPrHead : IPrHead
{
    /// <summary>The most files whose diff is read; the ones past it come back with none.</summary>
    internal const int MaxDiffs = 300;

    public async ValueTask<Result<PrHeadState>> Read(string repoPath, int number, string commit, CancellationToken cancellationToken)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"refs/pull/{number}/head");
        var listed = await GitProcess.Run(repoPath, ["ls-remote", "origin", name], cancellationToken).ConfigureAwait(false);
        var tab = listed.Output.IndexOf('\t', StringComparison.Ordinal);
        if (listed.Exit != 0 || tab <= 0)
        {
            return Unread(name, listed);
        }

        var head = listed.Output[..tab];
        if (string.Equals(head, commit, StringComparison.OrdinalIgnoreCase))
        {
            return new PrHeadState(head, Holds: true);
        }

        var fetched = await GitProcess.Run(repoPath, ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "origin", name], cancellationToken).ConfigureAwait(false);
        if (fetched.Exit != 0)
        {
            return Unread(name, fetched);
        }

        var ancestor = await GitProcess.Run(repoPath, ["merge-base", "--is-ancestor", commit, head], cancellationToken).ConfigureAwait(false);
        return new PrHeadState(head, ancestor.Exit == 0 || await HasChange(repoPath, head, commit, cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<Result<IReadOnlyList<PrFile>>> Fetch(string repoPath, int number, string commit, string baseBranch, CancellationToken cancellationToken)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"refs/pull/{number}/head");
        var fetched = await GitProcess.Run(repoPath, ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "origin", name, $"+refs/heads/{baseBranch}:refs/remotes/origin/{baseBranch}"], cancellationToken).ConfigureAwait(false);
        if (fetched.Exit != 0)
        {
            return Unread(name, fetched);
        }

        var has = await GitProcess.Run(repoPath, ["cat-file", "-e", commit + "^{commit}"], cancellationToken).ConfigureAwait(false);
        if (has.Exit != 0)
        {
            return SindriErrors.SkillPrFetchFailed.With($"origin's {name} no longer holds {commit}: the head moved, so call again");
        }

        var range = $"origin/{baseBranch}...{commit}";
        var changed = await GitProcess.Run(repoPath, ["-c", "core.quotePath=false", "diff", "--name-only", "--no-renames", "-z", range], cancellationToken).ConfigureAwait(false);
        return changed.Exit == 0 ? await Diffs(repoPath, name, range, changed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries), cancellationToken).ConfigureAwait(false) : Unread(name, changed);
    }

    // why one run a file: a type change writes two 'diff --git' parts for one path, so one run can't be cut apart safely
    private static async ValueTask<Result<IReadOnlyList<PrFile>>> Diffs(string repoPath, string name, string range, string[] paths, CancellationToken cancellationToken)
    {
        var files = new List<PrFile>(paths.Length);
        foreach (var path in paths)
        {
            if (files.Count >= MaxDiffs)
            {
                files.Add(new PrFile(path, string.Empty));
                continue;
            }

            // why '--no-ext-diff' and '--no-textconv': reading a stranger's change runs no program
            var shown = await GitProcess.Run(repoPath, ["--literal-pathspecs", "-c", "core.quotePath=false", "diff", "--no-renames", "--no-ext-diff", "--no-textconv", "--no-color", "-U5", range, "--", path], cancellationToken).ConfigureAwait(false);
            if (shown.Exit != 0)
            {
                return Unread(name, shown);
            }

            files.Add(new PrFile(path, shown.Output, shown.Output.Contains("\nBinary files ", StringComparison.Ordinal)));
        }

        return files;
    }

    // Applying the fix to the head changes nothing: it got there rebased, squashed or force-pushed. A conflict or a different tree says it didn't.
    private static async ValueTask<bool> HasChange(string repoPath, string head, string commit, CancellationToken cancellationToken)
    {
        var merged = await GitProcess.Run(repoPath, ["merge-tree", "--write-tree", head, commit], cancellationToken).ConfigureAwait(false);
        var tree = await GitProcess.Run(repoPath, ["rev-parse", head + "^{tree}"], cancellationToken).ConfigureAwait(false);
        return merged.Exit == 0 && tree.Exit == 0 && string.Equals(merged.Output, tree.Output, StringComparison.Ordinal);
    }

    private static Error Unread(string name, GitRun run) =>
        SindriErrors.SkillPrFetchFailed.With($"origin's {name} can't be read: {Redactor.Default.Scrub(run.Error.Trim()).Text}");
}
