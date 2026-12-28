using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The git adapter against the worktree-changes contract, on a real temp repo.</summary>
[Lane(TestLane.Integration)]
public sealed class GitWorktreeChangesContractTests : WorktreeChangesContract, IDisposable
{
    private readonly List<TempGitRepo> _repos = [];

    public void Dispose()
    {
        foreach (var repo in _repos)
        {
            repo.Dispose();
        }
    }

    protected override async ValueTask<WorktreeChangesFixture> Create()
    {
        var repo = await TempGitRepo.Create(2);
        _repos.Add(repo);
        var start = (await repo.Git("rev-parse", "HEAD~1")).Trim();
        return new WorktreeChangesFixture(new GitWorktreeChanges(), repo.Path, start, Path.Combine(Path.GetTempPath(), "aw-no-such-" + Path.GetRandomFileName()),
            async files =>
            {
                foreach (var file in files)
                {
                    var full = Path.Combine(repo.Path, file);
                    _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    await File.WriteAllTextAsync(full, "x", TestContext.Current.CancellationToken);
                }
            },
            () => TempGitRepo.GitIn(repo.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "more"));
    }
}
