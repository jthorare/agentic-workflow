using Aw.Kernel;
using Aw.Scrub;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Workflow;

namespace Aw.Sindri.Host.Scrub;

/// <summary><see cref="IBranchChanges"/> through git: the name-status of the diff, its zero-context patch for the added lines, and the log for the commits.</summary>
internal sealed class GitBranchChangesAdapter(ScrubGitRunner git) : IBranchChanges
{
    private const char FieldSeparator = '\u001f';

    public async ValueTask<Result<BranchChanges>> Between(string worktree, string baseSha, string head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseSha);
        ArgumentNullException.ThrowIfNull(head);
        var names = await Git(worktree, ["-c", "core.quotepath=false", "diff", "--name-status", "-z", "--no-renames", "--no-relative", "--no-color", baseSha, head], cancellationToken).ConfigureAwait(false);
        var patch = await Git(worktree, DiffAddedLines.GitArgs(baseSha, head), cancellationToken).ConfigureAwait(false);
        var log = await Git(worktree, ["-c", "core.quotepath=false", "log", "--reverse", $"--format=%H{FieldSeparator}%P{FieldSeparator}%s", $"{baseSha}..{head}"], cancellationToken).ConfigureAwait(false);
        if (names.IsError || patch.IsError || log.IsError)
        {
            return names.IsError ? names.Error : patch.IsError ? patch.Error : log.Error;
        }

        var added = DiffAddedLines.Parse(patch.Value, WorkflowErrors.EffectFailed);
        return added.IsError
            ? added.Error
            : new BranchChanges(Files(names.Value), [.. added.Value.Select(static l => new AddedLine(l.Path, l.Line, l.Text))], Commits(log.Value));
    }

    private async ValueTask<Result<string>> Git(string worktree, string[] args, CancellationToken cancellationToken)
    {
        var run = await git(worktree, args, cancellationToken).ConfigureAwait(false);
        return run.Exit == 0 ? run.Output : WorkflowErrors.EffectFailed.With($"git {args[2]} failed in {worktree}: {run.Error.Trim()}");
    }

    private static List<ChangedFile> Files(string nameStatus) =>
        [.. nameStatus.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Chunk(2)
            .Where(static f => f.Length == 2)
            .Select(static f => new ChangedFile(f[1], f[0][0] switch { 'A' => ChangeKind.Added, 'D' => ChangeKind.Deleted, _ => ChangeKind.Modified }))
            .OrderBy(static f => f.Path, StringComparer.Ordinal)];

    private static List<ChangedCommit> Commits(string log) =>
        [.. log.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => line.Split(FieldSeparator, 3))
            .Where(static f => f.Length == 3)
            .Select(static f => new ChangedCommit(f[0], f[2], f[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 1))];
}
