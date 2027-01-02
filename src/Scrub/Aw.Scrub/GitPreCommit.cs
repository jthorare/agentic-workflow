using Aw.Kernel;

namespace Aw.Scrub;

/// <summary>Where the hook lives, the hook file and the staged diff, over git. Not hardened: the repo is one the owner approved or is committing in, and core.hooksPath must be read, not blanked.</summary>
internal sealed class GitPreCommit(ScrubGitRunner git)
{
    public string StableBin { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "sindri");

    public static string RunningBin => Environment.ProcessPath ?? "sindri";

    public static async ValueTask<string?> ReadHook(string path, CancellationToken cancellationToken) =>
        File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : null;

    public static async ValueTask WriteHook(string path, string text, CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);   // why: git-path always names a file inside a hooks directory
        await File.WriteAllTextAsync(path, text, cancellationToken).ConfigureAwait(false);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    public async ValueTask<Result<HookLocation>> HookPath(string? repo, CancellationToken cancellationToken)
    {
        var folder = repo ?? ".";
        var hook = await git(folder, ["rev-parse", "--path-format=absolute", "--git-path", "hooks/pre-commit"], cancellationToken).ConfigureAwait(false);
        var common = hook.Exit == 0
            ? await git(folder, ["rev-parse", "--path-format=absolute", "--git-common-dir"], cancellationToken).ConfigureAwait(false)
            : hook;
        if (hook.Exit != 0 || common.Exit != 0)
        {
            return ScrubErrors.NotARepo.With($"{Path.GetFullPath(folder)} is not a git repository");
        }

        var root = common.Output.TrimEnd('/') + "/";
        return new HookLocation(hook.Output, hook.Output.StartsWith(root, StringComparison.Ordinal));
    }

    public async ValueTask<Result<IReadOnlyList<AddedLine>>> StagedAddedLines(string? repo, CancellationToken cancellationToken)
    {
        var folder = repo ?? ".";
        // Neither needs the other's answer, and a commit waits for both: run them together.
        var merging = git(folder, ["rev-parse", "--path-format=absolute", "--git-path", "MERGE_HEAD"], cancellationToken);
        var diffing = StagedDiff(folder, parent: null, cancellationToken).AsTask();
        await Task.WhenAll(merging, diffing).ConfigureAwait(false);
        var mergeHead = await merging.ConfigureAwait(false);
        if (mergeHead.Exit != 0)
        {
            return ScrubErrors.NotARepo.With($"{Path.GetFullPath(folder)} is not a git repository");
        }

        var headDiff = await diffing.ConfigureAwait(false);
        if (headDiff.IsError)
        {
            return headDiff.Error;
        }

        var added = headDiff.Value.Count == 0 || !File.Exists(mergeHead.Output)
            ? headDiff
            : await FilterMergeParents(folder, mergeHead.Output, headDiff.Value, cancellationToken).ConfigureAwait(false);
        return added.IsError || !added.Value.Any(static l => l.Text.Contains('\0', StringComparison.Ordinal))
            ? added
            : MarkBinary(folder, added.Value, await git(folder, DiffAddedLines.BinaryArgs("--cached"), cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Marks the lines of the files git calls binary. Only a staged NUL byte makes the caller ask; a failed or late answer is an error, so the scan refuses.</summary>
    /// <param name="folder">The repo, for the error.</param>
    /// <param name="lines">The staged added lines.</param>
    /// <param name="numstat">Git's answer to <see cref="DiffAddedLines.BinaryArgs"/>.</param>
    /// <returns>The lines, or SND-SCRUB-005.</returns>
    internal static Result<IReadOnlyList<AddedLine>> MarkBinary(string folder, IReadOnlyList<AddedLine> lines, ScrubGitRun numstat)
    {
        if (numstat.Exit != 0)
        {
            return ScrubErrors.GitFailed.With($"git diff --cached --numstat failed in {Path.GetFullPath(folder)}: {numstat.Error.Trim()}");
        }

        var binary = DiffAddedLines.BinaryPaths(numstat.Output);
        return Results.Success<IReadOnlyList<AddedLine>>([.. lines.Select(l => binary.Contains(l.Path) ? l with { InBinaryFile = true } : l)]);
    }

    private async ValueTask<Result<IReadOnlyList<AddedLine>>> FilterMergeParents(
        string folder,
        string mergeHeadPath,
        IReadOnlyList<AddedLine> headAdded,
        CancellationToken cancellationToken)
    {
        var rawParents = await File.ReadAllLinesAsync(mergeHeadPath, cancellationToken).ConfigureAwait(false);
        var current = headAdded;
        foreach (var raw in rawParents)
        {
            var parent = raw.Trim();
            if (parent.Length == 0)
            {
                continue;
            }

            if (parent.StartsWith('-'))
            {
                return ScrubErrors.GitFailed.With($"invalid MERGE_HEAD entry in {Path.GetFullPath(folder)}");
            }

            var parentDiff = await StagedDiff(folder, parent, cancellationToken).ConfigureAwait(false);
            if (parentDiff.IsError)
            {
                return parentDiff.Error;
            }

            var parentLocations = parentDiff.Value.Select(static l => (l.Path, l.Line)).ToHashSet();
            current = [.. current.Where(l => parentLocations.Contains((l.Path, l.Line)))];
            if (current.Count == 0)
            {
                break;
            }
        }

        return Results.Success(current);
    }

    private async ValueTask<Result<IReadOnlyList<AddedLine>>> StagedDiff(string folder, string? parent, CancellationToken cancellationToken)
    {
        var args = parent is null ? DiffAddedLines.GitArgs("--cached") : DiffAddedLines.GitArgs("--cached", parent, "--");
        var diff = await git(folder, args, cancellationToken).ConfigureAwait(false);
        if (diff.Exit != 0)
        {
            var command = parent is null ? "git diff --cached" : $"git diff --cached {parent}";
            return ScrubErrors.GitFailed.With($"{command} failed in {Path.GetFullPath(folder)}: {diff.Error.Trim()}");
        }

        var added = DiffAddedLines.Parse(diff.Output, ScrubErrors.GitFailed);
        if (added.IsError)
        {
            return added.Error;
        }

        IReadOnlyList<AddedLine> lines = [.. added.Value.Select(static l => new AddedLine(l.Path, l.Line, l.Text))];
        return Results.Success(lines);
    }
}
