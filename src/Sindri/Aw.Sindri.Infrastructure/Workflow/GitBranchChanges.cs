using Aw.Kernel;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Workflow;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary><see cref="IBranchChanges"/> through git: the name-status of the diff, its zero-context patch for the added lines, and the log for the commits.</summary>
internal sealed class GitBranchChanges : IBranchChanges
{
    private const char FieldSeparator = '\u001f';

    public async ValueTask<Result<BranchChanges>> Between(string worktree, string baseSha, string head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseSha);
        ArgumentNullException.ThrowIfNull(head);
        var names = await Git(worktree, ["-c", "core.quotepath=false", "diff", "--name-status", "--no-renames", "--no-color", baseSha, head], cancellationToken).ConfigureAwait(false);
        var patch = await Git(worktree, DiffAddedLines.GitArgs(baseSha, head), cancellationToken).ConfigureAwait(false);
        var log = await Git(worktree, ["-c", "core.quotepath=false", "log", "--reverse", $"--format=%H{FieldSeparator}%P{FieldSeparator}%s", $"{baseSha}..{head}"], cancellationToken).ConfigureAwait(false);
        return names.IsError || patch.IsError || log.IsError
            ? (names.IsError ? names.Error : patch.IsError ? patch.Error : log.Error)
            : new BranchChanges(Files(names.Value), AddedLines(patch.Value), Commits(log.Value));
    }

    private static async ValueTask<Result<string>> Git(string worktree, string[] args, CancellationToken cancellationToken)
    {
        var run = await GitProcess.Run(worktree, args, cancellationToken).ConfigureAwait(false);
        return run.Exit == 0 ? run.Output : WorkflowErrors.EffectFailed.With($"git {args[2]} failed in {worktree}: {run.Error.Trim()}");
    }

    private static List<ChangedFile> Files(string nameStatus) =>
        [.. nameStatus.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => line.Split('\t', 2))
            .Where(static f => f.Length == 2)
            .Select(static f => new ChangedFile(f[1], f[0][0] switch { 'A' => ChangeKind.Added, 'D' => ChangeKind.Deleted, _ => ChangeKind.Modified }))
            .OrderBy(static f => f.Path, StringComparer.Ordinal)];

    // The '+' lines of the zero-context patch, read by the one hunk-counting parser the scrub and the PR secret gate use.
    private static List<AddedLine> AddedLines(string patch) =>
        [.. DiffAddedLines.Parse(patch).Select(static l => new AddedLine(l.Path, l.Line, l.Text))];

    private static List<ChangedCommit> Commits(string log) =>
        [.. log.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => line.Split(FieldSeparator, 3))
            .Where(static f => f.Length == 3)
            .Select(static f => new ChangedCommit(f[0], f[2], f[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 1))];
}
