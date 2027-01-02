using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Places commits of a repository in folders of their own. A checkout runs nothing that the repository brings.</summary>
internal static class ProofCheckouts
{
    private static readonly TimeSpan _budget = TimeSpan.FromMinutes(2);

    // why: the tree must be the commit's own, and the checkout must run nothing
    private static readonly string[] _safe =
        ["--no-replace-objects", "-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false", "-c", "submodule.recurse=false"];

    /// <summary>Checks out the pull request's head.</summary>
    /// <param name="ask">The run.</param>
    /// <param name="tree">The new folder.</param>
    /// <param name="cancellationToken">Stops git.</param>
    /// <returns>Why it failed, or null.</returns>
    internal static async ValueTask<Error?> Head(ProofCommandAsk ask, string tree, CancellationToken cancellationToken)
    {
        if (!FixProof.IsCommit(ask.Head))
        {
            return SindriErrors.ProofHeadMismatch.With("A proof needs a whole commit hash");
        }

        await Fetch(ask.RepoPath, ask.Head, string.Create(CultureInfo.InvariantCulture, $"refs/pull/{ask.Pull}/head"), cancellationToken).ConfigureAwait(false);
        return await Place(ask.RepoPath, ask.Head, tree, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The commit that the pull request started from.</summary>
    /// <param name="ask">The run; its head is there already.</param>
    /// <param name="cancellationToken">Stops git.</param>
    /// <returns>The commit, or SND-PROOF-011.</returns>
    internal static async ValueTask<Result<string>> MergeBase(ProofCommandAsk ask, CancellationToken cancellationToken)
    {
        if (ask.BaseBranch is not { } branch || !IsBranch(branch) || !FixProof.IsCommit(ask.BaseSha))
        {
            return SindriErrors.ProofToolError.With("The forge does not say which commit the pull request is based on, so there is nothing to compare with");
        }

        var tip = ask.BaseSha ?? string.Empty;
        await Fetch(ask.RepoPath, tip, "refs/heads/" + branch, cancellationToken).ConfigureAwait(false);
        var found = await GitProcess.Run(ask.RepoPath, ["--no-replace-objects", "merge-base", tip, ask.Head], cancellationToken).ConfigureAwait(false);
        return found.Exit == 0 && FixProof.IsCommit(found.Output.Trim()) ? found.Output.Trim()
            : SindriErrors.ProofToolError.With("Git found no common commit of the pull request and its base branch");
    }

    /// <summary>Whether the pull request changes one of these files.</summary>
    /// <param name="ask">The run.</param>
    /// <param name="from">The commit it started from.</param>
    /// <param name="files">The files, from the repository's root.</param>
    /// <param name="cancellationToken">Stops git.</param>
    /// <returns>True when it does, or when git can't say.</returns>
    internal static async ValueTask<bool> Changes(ProofCommandAsk ask, string from, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            return false;
        }

        var listed = await GitProcess.Run(
            ask.RepoPath, ["--no-replace-objects", "--literal-pathspecs", "diff", "--no-ext-diff", "--name-only", from, ask.Head, "--", .. files],
                cancellationToken).ConfigureAwait(false);
        return listed.Exit != 0 || listed.Output.Trim().Length > 0;
    }

    /// <summary>Checks out one commit that the repository has.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="tree">The new folder.</param>
    /// <param name="cancellationToken">Stops git.</param>
    /// <returns>Why it failed, or null.</returns>
    internal static async ValueTask<Error?> Place(string repo, string commit, string tree, CancellationToken cancellationToken)
    {
        var cloned = await GitProcess.Run(repo,
            [.. _safe, "clone", "--quiet", "--local", "--shared", "--no-checkout", "--", repo, tree],
            cancellationToken, budget: _budget).ConfigureAwait(false);
        var placed = cloned.Exit == 0
            ? await GitProcess.Run(tree, [.. _safe, "checkout", "--quiet", "--detach", commit, "--"], cancellationToken, budget: _budget)
                .ConfigureAwait(false)
            : cloned;
        cancellationToken.ThrowIfCancellationRequested();
        if (placed.Exit != 0)
        {
            return SindriErrors.ProofHeadMismatch.With($"Git could not check out {commit} (fix: push the commit, then run the proof again)");
        }

        var at = await GitProcess.Run(tree, ["rev-parse", "HEAD"], cancellationToken).ConfigureAwait(false);
        return string.Equals(at.Output, commit, StringComparison.OrdinalIgnoreCase)
            ? null
            : SindriErrors.ProofHeadMismatch.With("The checkout is not at the commit that was asked for");
    }

    private static async ValueTask Fetch(string repo, string commit, string name, CancellationToken cancellationToken)
    {
        var has = await GitProcess.Run(repo, ["cat-file", "-e", commit + "^{commit}"], cancellationToken).ConfigureAwait(false);
        if (has.Exit != 0)
        {
            _ = await GitProcess.Run(repo,
                ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "origin", name],
                cancellationToken, budget: _budget).ConfigureAwait(false);
        }
    }

    // a name that git can't take for an option, a range or a refspec
    private static bool IsBranch(string name) =>
        name.Length is > 0 and <= 200 && name[0] != '-' && !name.Contains("..", StringComparison.Ordinal)
        && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '+' or '#' or '@');
}
