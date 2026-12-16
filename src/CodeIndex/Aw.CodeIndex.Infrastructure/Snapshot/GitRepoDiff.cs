using System.Globalization;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Snapshot;

/// <summary>
/// A branch as a diff, read with git only (issue 4928): 'git merge-base', then 'git diff --unified=0 -M' from the merge base to the head,
/// and 'git cat-file' for a file at the head. Local refs only, no fetch, no working-tree read, through <see cref="CleanGit"/>.
/// </summary>
internal sealed class GitRepoDiff : IRepoDiff
{
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public async ValueTask<Result<string>> MainCheckout(string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        var common = await GitProcess.Run(path, _timeout, cancellationToken, "rev-parse", "--path-format=absolute", "--git-common-dir").ConfigureAwait(false);
        if (common.IsError || common.Value.Exit != 0)
        {
            return common.IsError ? common.Error : CodeIndexErrors.RepoNotFound.With("the path is not in a git repo");
        }

        var folder = Path.TrimEndingDirectorySeparator(common.Value.Stdout.Trim());
        if (string.Equals(Path.GetFileName(folder), ".git", StringComparison.Ordinal) && Path.GetDirectoryName(folder) is { } checkout)
        {
            return checkout;
        }

        var top = await GitProcess.Run(path, _timeout, cancellationToken, "rev-parse", "--show-toplevel").ConfigureAwait(false);
        if (top.IsError)
        {
            return top.Error;
        }

        var (exit, stdout) = top.Value;
        return exit == 0 ? Path.TrimEndingDirectorySeparator(stdout.Trim()) : CodeIndexErrors.RepoNotFound.With("the repo has no checkout");
    }

    /// <inheritdoc />
    public async ValueTask<Result<RepoChanges>> Changes(string path, string? baseRef, string? headRef, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Refused(baseRef) || Refused(headRef))
        {
            return CodeIndexErrors.QueryInvalid.With("a ref is empty, starts with '-', or holds a space or a control character");
        }

        var head = await Resolve(path, headRef ?? "HEAD", cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var tip = baseRef is null ? await DefaultTip(path, cancellationToken).ConfigureAwait(false) : await Resolve(path, baseRef, cancellationToken).ConfigureAwait(false);
        if (tip.IsError)
        {
            return tip.Error;
        }

        var mergeBase = await MergeBase(path, tip.Value, head.Value, cancellationToken).ConfigureAwait(false);
        if (mergeBase.IsError)
        {
            return mergeBase.Error;
        }

        var diff = await GitProcess.Run(path, _timeout, cancellationToken, "diff", "--no-color", "--no-ext-diff", "--no-textconv", "--unified=0", "-M", mergeBase.Value.Value, head.Value.Value).ConfigureAwait(false);
        return diff.IsError ? diff.Error
            : diff.Value.Exit != 0 ? Failed("diff", diff.Value.Exit)
            : new RepoChanges(mergeBase.Value, head.Value, UnifiedDiff.Parse(diff.Value.Stdout));
    }

    /// <inheritdoc />
    public async ValueTask<Result<string?>> Text(string path, CommitSha commit, string file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(file);
        var spec = commit.Value + ":" + file;
        var size = await GitProcess.Run(path, _timeout, cancellationToken, "cat-file", "-s", spec).ConfigureAwait(false);
        if (size.IsError)
        {
            return size.Error;
        }

        if (size.Value.Exit != 0 || !long.TryParse(size.Value.Stdout.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) || bytes > CodeIndexRules.MaxDiffFileBytes)
        {
            return Results.Success<string?>(value: null);
        }

        var blob = await GitProcess.Run(path, _timeout, cancellationToken, "cat-file", "blob", spec).ConfigureAwait(false);
        if (blob.IsError)
        {
            return blob.Error;
        }

        var (status, text) = blob.Value;
        return Results.Success(status == 0 ? text : null);
    }

    private static bool Refused(string? reference)
        => reference is not null && (reference.Length == 0 || reference.StartsWith('-') || reference.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)));

    private static async ValueTask<Result<CommitSha>> Resolve(string path, string reference, CancellationToken cancellationToken)
    {
        var resolved = await GitProcess.Run(path, _timeout, cancellationToken, "rev-parse", "--verify", "--quiet", reference + "^{commit}").ConfigureAwait(false);
        return resolved.IsError ? resolved.Error
            : resolved.Value.Exit == 0 && CommitSha.TryFrom(resolved.Value.Stdout.Trim(), out var sha) ? sha
            : CodeIndexErrors.RepoNotFound.With($"the ref '{reference}' is not a commit in the repo");
    }

    /// <summary>The first default branch ref that exists, the base when none is named.</summary>
    private static async ValueTask<Result<CommitSha>> DefaultTip(string path, CancellationToken cancellationToken)
    {
        foreach (var name in DefaultBranchRefs.InOrder)
        {
            var tip = await Resolve(path, name, cancellationToken).ConfigureAwait(false);
            if (tip.IsSuccess)
            {
                return tip;
            }
        }

        return CodeIndexErrors.RepoNotFound.With("no origin/HEAD, main or master to diff against (fix: pass --base <ref>)");
    }

    private static async ValueTask<Result<CommitSha>> MergeBase(string path, CommitSha tip, CommitSha head, CancellationToken cancellationToken)
    {
        var found = await GitProcess.Run(path, _timeout, cancellationToken, "merge-base", tip.Value, head.Value).ConfigureAwait(false);
        return found.IsError ? found.Error
            : found.Value.Exit == 0 && CommitSha.TryFrom(found.Value.Stdout.Trim(), out var sha) ? sha
            : CodeIndexErrors.RepoNotFound.With("the base and the head share no commit");
    }

    private static Error Failed(string verb, int exit) =>
        CodeIndexErrors.RepoNotFound.With(string.Create(CultureInfo.InvariantCulture, $"git {verb} exited {exit}"));
}
