using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>What a sweep leaves alone (issue 6140): a merged tree with ignored files worth keeping, and, for a session, a tree it did not make.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeSweepKeepsTests
{
    [Theory]
    [InlineData(true, ".env", ".env")]
    [InlineData(false, ".env", ".env")]
    [InlineData(true, "out/report.md", "out/")]   // git names the ignored folder, not the file in it
    public async Task A_merged_tree_with_an_ignored_file_is_skipped_and_named_with_the_file(bool apply, string file, string named)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Merged(rig, WorktreeRig.Human(), "feat/kept");
        await Ignore(rig, ".env", "out/");
        await Write(tree, file);

        var sweep = (await rig.Sweep(WorktreeRig.Human(), apply)).Value;

        Assert.Empty(sweep.Reclaimed);
        var skip = Assert.Single(sweep.Skipped);
        Assert.Equal(SindriErrors.WorktreeDirty.Code, skip.Code);
        Assert.Contains(tree, skip.Reason, StringComparison.Ordinal);
        Assert.Contains(named, skip.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(tree, file)));
    }

    [Fact]
    public async Task A_merged_tree_whose_only_ignored_files_are_build_output_goes()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Merged(rig, WorktreeRig.Human(), "feat/built");
        await Ignore(rig, "bin/");
        await Write(tree, "src/bin/app.dll");

        var sweep = (await rig.Sweep(WorktreeRig.Human(), apply: true)).Value;

        Assert.Empty(sweep.Skipped);
        _ = Assert.Single(sweep.Reclaimed);
        Assert.False(Directory.Exists(tree));
    }

    [Fact]
    public async Task A_file_that_appears_after_the_sweep_looked_still_keeps_the_tree()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Merged(rig, WorktreeRig.Human(), "feat/late");
        await Ignore(rig, ".env");
        rig.LateFile = ".env";

        var sweep = (await rig.Sweep(WorktreeRig.Human(), apply: true)).Value;

        Assert.Empty(sweep.Reclaimed);
        var skip = Assert.Single(sweep.Skipped);
        Assert.Equal(SindriErrors.WorktreeDirty.Code, skip.Code);
        Assert.Contains(".env", skip.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(tree, ".env")));
    }

    [Fact]
    public async Task A_session_sweeps_only_the_trees_it_made()
    {
        using var rig = await WorktreeRig.Create();
        var persons = await Merged(rig, WorktreeRig.Human(), "feat/persons");
        var others = await Merged(rig, WorktreeRig.Session(WorktreeRig.Launch2), "feat/others");
        var own = await Merged(rig, WorktreeRig.Session(), "feat/own");

        var sweep = (await rig.Sweep(WorktreeRig.Session(), apply: true)).Value;

        Assert.Equal([own], sweep.Reclaimed.Select(static w => w.Path), StringComparer.Ordinal);
        Assert.Empty(sweep.Skipped);
        Assert.True(Directory.Exists(persons));
        Assert.True(Directory.Exists(others));
    }

    // a tracked tree whose branch has a commit of its own that came into main through a merge commit
    private static async Task<string> Merged(WorktreeRig rig, CallerContext caller, string branch)
    {
        var made = (await rig.Create(caller, branch)).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge " + branch, branch);
        return made.Path;
    }

    private static async Task Ignore(WorktreeRig rig, params string[] rules)
    {
        var info = Path.Combine(rig.Repo.Path, ".git", "info");
        _ = Directory.CreateDirectory(info);
        await File.AppendAllLinesAsync(Path.Combine(info, "exclude"), rules, TestContext.Current.CancellationToken);
    }

    private static async Task Write(string tree, string file)
    {
        var path = Path.Combine(tree, file);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);   // why: a path in a tree has a folder
        await File.WriteAllTextAsync(path, "work", TestContext.Current.CancellationToken);
    }
}
