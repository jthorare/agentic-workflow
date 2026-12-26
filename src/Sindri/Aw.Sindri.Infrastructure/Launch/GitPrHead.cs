using System.Globalization;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary><see cref="IPrHead"/> over git: 'ls-remote' of 'refs/pull/N/head', and a fetch plus 'merge-base' and 'merge-tree' only when the head isn't the commit. It writes no ref and no FETCH_HEAD.</summary>
internal sealed class GitPrHead : IPrHead
{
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

    public async ValueTask<Result<IReadOnlyList<string>>> Fetch(string repoPath, int number, string commit, string baseBranch, CancellationToken cancellationToken)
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

        var changed = await GitProcess.Run(repoPath, ["-c", "core.quotePath=false", "diff", "--name-only", "--no-renames", "-z", $"origin/{baseBranch}...{commit}"], cancellationToken).ConfigureAwait(false);
        return changed.Exit == 0 ? Results.Success<IReadOnlyList<string>>(changed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) : Unread(name, changed);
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
