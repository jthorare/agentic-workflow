using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// What 'git status' says nothing about and a remove would delete (issue 6131): an operation under way, and changes in files marked assume-unchanged or skip-worktree. Every remove asks here first.
/// When git or the disk can't answer, the tree stays. git runs hardened, so reading a tree starts no fsmonitor program or hook its config names. Behaviour ported from Clawban, rust/crates/clawban-integrations/src/worktree/content.rs at d9da3b56ed (see NOTICE.md).
/// </summary>
internal static class WorktreeUnfinished
{
    private const int MaxNamed = 5;

    // what git keeps in a worktree's own git folder while something is half done; a rebase can hold the later ones too, so it comes first
    private static readonly (string Name, string What)[] _underWay =
    [
        ("rebase-merge", "a rebase"),
        ("rebase-apply", "a rebase"),
        ("MERGE_HEAD", "a merge"),
        ("CHERRY_PICK_HEAD", "a cherry-pick"),
        ("REVERT_HEAD", "a revert"),
        ("sequencer", "a cherry-pick or revert"),
        ("BISECT_LOG", "a bisect"),
    ];

    // the same for what git keeps as a ref, which a repo with reftables has no file for. Each exits 0 while it is there and 1 when it is not.
    // why not the NOTES_MERGE_WORKTREE folder: git leaves it behind, empty, after the merge ends
    private static readonly (string[] Query, string What)[] _underWayRefs =
    [
        (["rev-parse", "--verify", "--quiet", "CHERRY_PICK_HEAD"], "a cherry-pick"),
        (["rev-parse", "--verify", "--quiet", "REVERT_HEAD"], "a revert"),
        (["symbolic-ref", "--quiet", "NOTES_MERGE_REF"], "a notes merge"),
    ];

    /// <summary>Why the worktree must stay.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>SND-WT-007 for an operation under way, SND-WT-004 for hidden changes, SND-WT-003 when it can't be told; null when nothing speaks against a remove.</returns>
    internal static async ValueTask<Error?> Why(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await UnderWay(path, cancellationToken).ConfigureAwait(false) ?? await Hidden(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Unknown(path, e.Message);   // boundary: a file that can't be looked at may hold anything
        }
    }

    /// <summary>Why a remove must leave the worktree, for a caller that has read its status: a tree with changes is refused as such, naming an operation under way too.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="dirty">The refusal for the changes 'git status' shows, or null when it shows none.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The refusal, or null when nothing speaks against a remove.</returns>
    internal static async ValueTask<Error?> Judge(string path, Error? dirty, CancellationToken cancellationToken)
    {
        var why = await Why(path, cancellationToken).ConfigureAwait(false);
        if (dirty is null)
        {
            return why;
        }

        return why is { } found && string.Equals(found.Code, SindriErrors.WorktreeInUse.Code, StringComparison.Ordinal)
            ? SindriErrors.WorktreeDirty.With($"{dirty.Message}\n{found.Message}")
            : dirty;
    }

    /// <summary>The operation under way, as a further line for a refusal that speaks of something else.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>A line break and the sentence, or empty when no operation is under way.</returns>
    internal static async ValueTask<string> Line(string path, CancellationToken cancellationToken)
    {
        try
        {
            // why not Why: it also reads the whole index for hidden changes, and only an operation under way is told here
            return await UnderWay(path, cancellationToken).ConfigureAwait(false) is { } why && string.Equals(why.Code, SindriErrors.WorktreeInUse.Code, StringComparison.Ordinal)
                ? "\n" + why.Message
                : string.Empty;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return string.Empty;   // boundary: the refusal it is added to stands without it
        }
    }

    private static async ValueTask<Error?> UnderWay(string path, CancellationToken cancellationToken)
    {
        var folder = await GitProcess.RunKeepingSystemConfig(path, ["rev-parse", "--path-format=absolute", "--git-dir"], cancellationToken).ConfigureAwait(false);
        if (folder.Exit != 0 || !Directory.Exists(folder.Output))
        {
            return Unknown(path, $"its git folder wasn't found: {folder.Error.Trim()}");
        }

        foreach (var (name, what) in _underWay)
        {
            if (Attributes(Path.Combine(folder.Output, name)) is not null)
            {
                return Busy(path, what);
            }
        }

        return await UnderWayRef(path, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Error?> UnderWayRef(string path, CancellationToken cancellationToken)
    {
        foreach (var (query, what) in _underWayRefs)
        {
            var found = await GitProcess.RunKeepingSystemConfig(path, query, cancellationToken).ConfigureAwait(false);
            if (found.Exit == 0)
            {
                return Busy(path, what);
            }

            if (found.Exit != 1)
            {
                return Unknown(path, $"git {query[0]} failed: {found.Error.Trim()}");
            }
        }

        return null;
    }

    private static Error Busy(string path, string what) => SindriErrors.WorktreeInUse.With($"{path} was left as it is: {what} is under way in it; finish or abort it first");

    private static async ValueTask<Error?> Hidden(string path, CancellationToken cancellationToken)
    {
        var listed = await GitProcess.RunKeepingSystemConfig(path, ["ls-files", "-v", "--stage", "-z"], cancellationToken).ConfigureAwait(false);
        if (listed.Exit != 0)
        {
            return Unknown(path, $"git ls-files failed: {listed.Error.Trim()}");
        }

        var changed = new List<string>();
        var files = new List<MarkedFile>();
        foreach (var file in listed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(MarkedFile.Parse).OfType<MarkedFile>())
        {
            if (file.Name.Contains('\uFFFD', StringComparison.Ordinal))
            {
                return Unknown(path, $"the name of a marked file is not UTF-8: {file.Name}");
            }

            var state = await Look(path, file, cancellationToken).ConfigureAwait(false);
            if (state == Marked.Unreadable)
            {
                return Unknown(path, $"git cat-file failed for the marked link {file.Name}");
            }

            if (state == Marked.ToHash)
            {
                files.Add(file);
            }
            else if (state == Marked.Changed)
            {
                changed.Add(file.Name);
            }
        }

        return await Differing(path, files, changed, cancellationToken).ConfigureAwait(false)
            ?? await ModesDiffering(path, files, changed, cancellationToken).ConfigureAwait(false)
            ?? Changes(path, changed);
    }

    private static async ValueTask<Marked> Look(string path, MarkedFile file, CancellationToken cancellationToken)
    {
        var onDisk = Path.Combine(path, file.Name);
        if (Attributes(onDisk) is not { } attributes)
        {
            return file.SkipWorktree ? Marked.Same : Marked.Changed;   // why: a sparse checkout leaves its skip-worktree files out, so nothing of them is lost
        }

        if (new FileInfo(onDisk).LinkTarget is { } target)
        {
            return await PointsAt(path, file, target, cancellationToken).ConfigureAwait(false);
        }

        return attributes.HasFlag(FileAttributes.Directory) ? Marked.Changed : Marked.ToHash;
    }

    private static async ValueTask<Marked> PointsAt(string path, MarkedFile file, string target, CancellationToken cancellationToken)
    {
        if (!file.IsLink)
        {
            return Marked.Changed;
        }

        var stored = await GitProcess.RunKeepingSystemConfig(path, ["cat-file", "blob", file.ObjectId], cancellationToken).ConfigureAwait(false);
        if (stored.Exit != 0)
        {
            return Marked.Unreadable;
        }

        return string.Equals(stored.Output, target.Trim(), StringComparison.Ordinal) ? Marked.Same : Marked.Changed;
    }

    // why hash-object with the path: git then applies the same content filters and line endings as when it added the file
    private static async ValueTask<Error?> Differing(string path, List<MarkedFile> files, List<string> changed, CancellationToken cancellationToken)
    {
        foreach (var batch in files.Chunk(100))
        {
            var hashed = await GitProcess.RunKeepingSystemConfig(path, ["hash-object", "--", .. batch.Select(static f => f.Name)], cancellationToken).ConfigureAwait(false);
            var ids = hashed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (hashed.Exit != 0 || ids.Length != batch.Length)
            {
                return Unknown(path, $"git hash-object failed: {hashed.Error.Trim()}");
            }

            changed.AddRange(batch.Where((file, i) => !string.Equals(file.ObjectId, ids[i], StringComparison.Ordinal)).Select(static f => f.Name));
        }

        return null;
    }

    // the executable bit counts unless the repo says it does not ('core.filemode'; git takes an unset one as true)
    private static async ValueTask<Error?> ModesDiffering(string path, List<MarkedFile> files, List<string> changed, CancellationToken cancellationToken)
    {
        if (files.Count == 0 || OperatingSystem.IsWindows())
        {
            return null;
        }

        var counts = await GitProcess.RunKeepingSystemConfig(path, ["config", "--type=bool", "--get", "core.filemode"], cancellationToken).ConfigureAwait(false);
        if (counts.Exit is not (0 or 1))
        {
            return Unknown(path, $"git config failed: {counts.Error.Trim()}");
        }

        if (string.Equals(counts.Output, "false", StringComparison.Ordinal))
        {
            return null;
        }

        foreach (var file in files)
        {
            if (FileModes.TryRead(Path.Combine(path, file.Name)) is not { } mode)
            {
                return Unknown(path, $"the mode of a marked file can't be read: {file.Name}");
            }

            if (mode.HasFlag(UnixFileMode.UserExecute) != string.Equals(file.Mode, "100755", StringComparison.Ordinal) && !changed.Contains(file.Name, StringComparer.Ordinal))
            {
                changed.Add(file.Name);
            }
        }

        return null;
    }

    private static Error? Changes(string path, List<string> changed) =>
        changed.Count == 0
            ? null
            : SindriErrors.WorktreeDirty.With($"{path} was left as it is: files marked assume-unchanged or skip-worktree have changes that git status does not show: {string.Join(", ", changed.Order(StringComparer.Ordinal).Take(MaxNamed))}{(changed.Count > MaxNamed ? ", …" : string.Empty)}");

    private static Error Unknown(string path, string why) => SindriErrors.WorktreeGitFailed.With($"{path} was left as it is: whether a remove would lose work can't be told: {why}");

    // null when nothing is there; a link counts as there even when its target is not. Any other failure is thrown, so it never reads as 'missing'.
    private static FileAttributes? Attributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;   // boundary: absent is the expected answer for most of these names
        }
    }

    // what a marked file is on disk: ToHash is a plain file, whose content git has to hash
    private enum Marked
    {
        Same,
        Changed,
        ToHash,
        Unreadable,
    }
}
