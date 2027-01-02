using System.Diagnostics;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The service's pass over the worktrees launches made under '.claude/worktrees', on this computer's own process table (issue 7651).</summary>
[Lane(TestLane.Integration)]
public sealed class LocalWorktreeCleanupTests
{
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('1', 32));

    [Fact]
    public async Task A_dead_clean_tree_of_an_opened_agent_goes()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);

        Assert.Equal(1, await Pass(rig));
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task An_opened_agents_tree_with_a_changed_file_stays()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);
        await BoardSettleRig.Write(path, "notes.txt");

        Assert.Equal(0, await Pass(rig));
        Assert.True(File.Exists(Path.Combine(path, "notes.txt")));
    }

    [Fact]
    public async Task A_clean_tree_of_an_ended_run_goes_on_every_system()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());

        Assert.Equal(1, await Pass(rig));
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task The_build_output_of_a_failed_run_goes_while_its_tree_waits()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger(), status: "failed");
        await rig.Ignore("artifacts/");
        await BoardSettleRig.Write(path, "artifacts/obj/project.assets.json");

        Assert.Equal(0, await Pass(rig));
        Assert.True(Directory.Exists(path));
        Assert.False(Directory.Exists(Path.Combine(path, "artifacts")));
    }

    [Fact]
    public async Task A_tree_with_a_live_session_keeps_its_folder_and_its_build_output()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Built(rig);
        rig.Sessions = rig.Seen(path);

        await Untouched(rig, path);
    }

    [Fact]
    public async Task A_tree_that_a_process_works_in_keeps_its_folder_and_its_build_output()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS(), "the process scan reads /proc or asks lsof");
        using var rig = await BoardSettleRig.Start();
        var path = await Built(rig);
        using var holder = Process.Start(new ProcessStartInfo("sleep", ["60"]) { WorkingDirectory = path, UseShellExecute = false })!;   // why: Start returns a process for a command it found
        try
        {
            await Untouched(rig, path);
        }
        finally
        {
            holder.Kill();
            await holder.WaitForExitAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_tree_with_an_open_pull_request_keeps_its_folder_and_its_build_output()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Built(rig);
        _ = rig.Forge.Add(BoardSettleRig.Api, 7, LaunchFolders.Branch(_launch), new string('a', 40));

        await Untouched(rig, path);
    }

    [Fact]
    public async Task The_sweep_command_lists_a_dead_tree_and_removes_it_only_when_applied()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);

        var preview = await rig.SweepCommand(apply: false);

        Assert.Equal(path, Assert.Single(preview.Reclaimed).Path);
        Assert.True(Directory.Exists(path));
        _ = Assert.Single((await rig.SweepCommand(apply: true)).Reclaimed);
        Assert.False(Directory.Exists(path));
    }

    // why the '.env': it keeps the tree, so only the build output can go
    [Fact]
    public async Task The_build_output_goes_when_the_pull_request_merged()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Built(rig);
        await rig.Ignore(".env");
        await BoardSettleRig.Write(path, ".env");
        _ = await rig.Card();
        rig.Pulls.Set(BoardSettleRig.Pr, merged: true, await rig.Trees.Repo.Git("-C", path, "rev-parse", "HEAD"));
        await rig.Cards.H.Boards.CatchUp();

        await OnlyOutputGone(rig, path);
    }

    [Fact]
    public async Task The_build_output_goes_when_a_run_succeeded()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        await rig.Ignore("artifacts/", ".env");
        await BoardSettleRig.Write(path, ".env");
        await BoardSettleRig.Write(path, "artifacts/obj/project.assets.json");

        await OnlyOutputGone(rig, path);
    }

    private static async Task OnlyOutputGone(BoardSettleRig rig, string path)
    {
        Assert.Equal(0, await Pass(rig));
        Assert.True(File.Exists(Path.Combine(path, ".env")));
        Assert.False(Directory.Exists(Path.Combine(path, "artifacts")));
    }

    private static async Task<string> Built(BoardSettleRig rig)
    {
        var path = await Opened(rig);
        await rig.Ignore("artifacts/");
        await BoardSettleRig.Write(path, "artifacts/obj/project.assets.json");
        return path;
    }

    private static async Task Untouched(BoardSettleRig rig, string path)
    {
        Assert.Equal(0, await Pass(rig));
        Assert.True(File.Exists(Path.Combine(path, "artifacts", "obj", "project.assets.json")));
    }

    private static async Task<int> Pass(BoardSettleRig rig) => (await rig.EndedRunTrees(static inner => inner, new EndedRunKept()).Run(TestContext.Current.CancellationToken)).Value;

    private static string Trigger() => new JsonObject { ["kind"] = "manual", ["payload"] = new JsonObject(), ["by"] = "human:cli" }.ToJsonString();

    private static async Task<string> Opened(BoardSettleRig rig)
    {
        var path = LaunchFolders.Opened(rig.Trees.Repo.Path, _launch);
        _ = await rig.Trees.Repo.Git("worktree", "add", "-q", "-b", LaunchFolders.Branch(_launch), path, "main");
        var now = rig.Cards.H.Boards.Slice.Clock.GetUtcNow();
        rig.Launches.Set(_launch, path, now.AddDays(-3), now.AddHours(-25));
        return path;
    }
}
