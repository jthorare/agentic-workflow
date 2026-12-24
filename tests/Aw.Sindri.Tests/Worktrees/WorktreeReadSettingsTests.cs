using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Every read of a worktree's status uses the same git settings.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeReadSettingsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("inspect")]
    [InlineData("summary")]
    [InlineData("ignored")]
    [InlineData("one-off summary")]
    [InlineData("run diff")]
    [InlineData("changed paths")]
    public async Task A_read_uses_the_settings(string read)
    {
        using var rig = await WorktreeRig.Create();
        var view = (await rig.Create(WorktreeRig.Human(), "feat/read")).Value;
        var head = await TempGitRepo.GitOut(view.Path, "rev-parse", "HEAD");
        var tracked = (await rig.Tracked()).Single();
        var marker = Path.Combine(rig.Repo.Path, "..", "marker");
        var script = Path.Combine(rig.Repo.Path, "..", "monitor.sh");
        _ = ExecutableScript.Write(script, $"touch '{marker}'\n", "/usr/bin/env bash");
        _ = await rig.Repo.Git("config", "core.fsmonitor", script);

        await Read(read, tracked, head);

        Assert.False(File.Exists(marker));
    }

    private static async Task Read(string read, ManagedWorktree tree, string head)
    {
        var inspector = new GitWorktreeInspector();
        switch (read)
        {
            case "inspect":
                _ = await inspector.Inspect(tree, Token);
                break;
            case "summary":
                _ = await inspector.StatusSummary(tree.Path, Token);
                break;
            case "ignored":
                _ = await inspector.Ignored(tree.Path, Token);
                break;
            case "one-off summary":
                _ = await new OneOffWorktrees(new GitWorktrees(), static _ => null).StatusSummary(tree.Path, Token);
                break;
            case "run diff":
                _ = await new GitRunDiff().IsEmpty(tree.Path, head, Token);
                break;
            default:
                _ = await new GitRunDiff().ChangedPaths(tree.Path, head, Token);
                break;
        }
    }
}
