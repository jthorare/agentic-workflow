using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A worktree is judged with the ignore rules that only the system git config names.</summary>
[Lane(TestLane.Integration)]
[Collection(ProcessEnvironment.Name)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeSystemConfigTests
{
    private const string Variable = "GIT_CONFIG_SYSTEM";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_tree_that_is_clean_through_a_system_excludes_file_is_shown_clean_and_removed()
    {
        using var rig = await WorktreeRig.Create();
        var view = (await rig.Create(WorktreeRig.Human(), "feat/excluded")).Value;
        var tracked = (await rig.Tracked()).Single();
        var excludes = Path.Combine(rig.Repo.Path, "..", "system-excludes");
        var system = Path.Combine(rig.Repo.Path, "..", "system.gitconfig");
        await File.WriteAllTextAsync(excludes, "*.log\n", Token);
        await File.WriteAllTextAsync(system, $"[core]\n\texcludesFile = {excludes}\n", Token);
        await File.WriteAllTextAsync(Path.Combine(view.Path, "build.log"), "log\n", Token);
        var before = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, system);
        try
        {
            var inspector = new GitWorktreeInspector();
            Assert.False((await inspector.Inspect(tracked, Token)).Dirty);
            Assert.Empty(await inspector.StatusSummary(view.Path, Token));
            var removed = await new GitWorktrees().Remove(view.Path, Token);
            Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, before);
        }
    }
}
