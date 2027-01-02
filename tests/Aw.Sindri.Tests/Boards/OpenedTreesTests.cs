using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The worktrees of agents opened on cards, and the build output of finished trees (issue 7651): 424 of them filled a disk.</summary>
[Lane(TestLane.Integration)]
public sealed class OpenedTreesTests
{
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('1', 32));
    private static readonly LaunchId _later = LaunchId.From("LCH-" + new string('2', 32));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_tree_of_an_agent_that_ended_goes_and_its_branch_stays()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);

        var swept = await Sweep(rig);

        Assert.Equal(path, Assert.Single(swept.Removed).Path);
        Assert.False(Directory.Exists(path));
        Assert.Contains(LaunchFolders.Branch(_launch), await rig.Trees.Repo.Git("branch", "--list", LaunchFolders.Branch(_launch)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("the agent runs", "has not ended")]
    [InlineData("the agent was asked for", "has not ended")]
    [InlineData("a later agent resumed in it", "has not ended")]
    [InlineData("nobody knows the agent", "is not known")]
    [InlineData("the collector sees a session in it", "claude-code/s-1")]
    [InlineData("a file git does not know", "notes.txt")]
    [InlineData("an open pull request from its branch", "acme/api#7 is open")]
    [InlineData("an open pull request under another name", "acme/api#7 is open")]
    [InlineData("the forge does not answer", "can't read the open pull requests")]
    [InlineData("a card in work shows the agent", "a card in work")]
    [InlineData("the agent ended an hour ago", "kept until")]
    public async Task A_tree_in_use_keeps_every_file(string held, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);
        await Build(rig, path);
        await Hold(rig, path, held);

        var swept = await Sweep(rig);

        Assert.Empty(swept.Removed);
        Assert.Empty(swept.Cleared);
        Assert.Contains(reason, swept.Kept[path], StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(path, "artifacts", "bin", "app.dll")));
    }

    [Fact]
    public async Task A_squash_merged_tree_goes_at_once_though_its_remote_branch_is_gone()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig, ended: TimeSpan.FromMinutes(1));
        var head = await Commit(rig, path);
        var card = await rig.Card();
        await LinkSession(rig, card);
        rig.Pulls.Set(BoardSettleRig.Pr, merged: true, head);

        _ = Assert.Single((await Sweep(rig)).Removed);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task A_commit_made_after_the_merge_keeps_the_tree()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);
        var head = await Commit(rig, path);
        _ = await rig.Card();
        rig.Pulls.Set(BoardSettleRig.Pr, merged: true, head);
        _ = await Commit(rig, path);

        var swept = await Sweep(rig);

        Assert.Empty(swept.Removed);
        Assert.Contains("push them first", swept.Kept[path], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_finished_tree_with_commits_nobody_else_holds_stays_and_loses_only_its_build_output()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);
        await Build(rig, path);
        await BoardSettleRig.Write(path, "artifacts/proof/screen.png");
        _ = await Commit(rig, path);

        var preview = await Sweep(rig, apply: false);
        Assert.True(Directory.Exists(Path.Combine(path, "artifacts", "obj")));
        var swept = await Sweep(rig);

        Assert.Equal([path], preview.Cleared);
        Assert.Equal([path], swept.Cleared);
        Assert.Equal(Path.Combine(path, "artifacts", "proof"), Assert.Single(Directory.EnumerateFileSystemEntries(Path.Combine(path, "artifacts"))));
        Assert.True(File.Exists(Path.Combine(path, "work-1.txt")));
    }

    [Fact]
    public async Task Artifacts_that_git_does_not_ignore_or_that_are_a_link_stay()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);
        var output = new Infrastructure.Worktrees.SdkBuildOutput();
        await BoardSettleRig.Write(path, "artifacts/obj/a.json");

        Assert.False(await output.Delete(path, Token));

        await rig.Ignore("artifacts");
        var elsewhere = Path.Combine(rig.Trees.Repo.Path, "elsewhere");
        Directory.Move(Path.Combine(path, "artifacts"), elsewhere);
        _ = Directory.CreateSymbolicLink(Path.Combine(path, "artifacts"), elsewhere);

        Assert.False(output.Has(path));
        Assert.False(await output.Delete(path, Token));
        Assert.True(File.Exists(Path.Combine(elsewhere, "obj", "a.json")));
    }

    [Fact]
    public async Task A_dry_run_removes_nothing_and_another_repo_is_not_looked_at()
    {
        using var rig = await BoardSettleRig.Start();
        var path = await Opened(rig);

        _ = Assert.Single((await Sweep(rig, apply: false)).Removed);
        Assert.Empty((await Sweep(rig, repo: "other")).Removed);
        Assert.True(Directory.Exists(path));
    }

    private static async Task<LocalWorktreeSweep> Sweep(BoardSettleRig rig, bool apply = true, string? repo = null)
    {
        await rig.Cards.H.Boards.CatchUp();
        return (await rig.EndedRunTrees(static inner => inner, new EndedRunKept()).Sweep(repo, apply, Token)).Value;
    }

    // a tree as an open leaves it: on its own branch at main, its agent ended
    private static async Task<string> Opened(BoardSettleRig rig, TimeSpan? ended = null)
    {
        var path = LaunchFolders.Opened(rig.Trees.Repo.Path, _launch);
        _ = await rig.Trees.Repo.Git("worktree", "add", "-q", "-b", LaunchFolders.Branch(_launch), path, "main");
        var now = rig.Cards.H.Boards.Slice.Clock.GetUtcNow();
        rig.Launches.Set(_launch, path, now.AddDays(-3), now - (ended ?? TimeSpan.FromHours(25)));
        return path;
    }

    private static async Task Build(BoardSettleRig rig, string path)
    {
        await rig.Ignore("artifacts/");
        await BoardSettleRig.Write(path, "artifacts/bin/app.dll");
        await BoardSettleRig.Write(path, "artifacts/obj/project.assets.json");
    }

    private static async Task<string> Commit(BoardSettleRig rig, string path)
    {
        var file = string.Create(CultureInfo.InvariantCulture, $"work-{Directory.EnumerateFiles(path, "work-*").Count() + 1}.txt");
        await BoardSettleRig.Write(path, file);
        _ = await rig.Trees.Repo.Git("-C", path, "add", file);
        _ = await rig.Trees.Repo.Git("-C", path, "-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "-q", "-m", file);
        return await rig.Trees.Repo.Git("-C", path, "rev-parse", "HEAD");
    }

    private static async Task LinkSession(BoardSettleRig rig, BoardCardId card) =>
        _ = (await rig.Cards.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_launch)), Token)).Value;

    private static Task Hold(BoardSettleRig rig, string path, string held) =>
        HoldByAgent(rig, path, held) ? Task.CompletedTask : HoldByWork(rig, path, held);

    private static bool HoldByAgent(BoardSettleRig rig, string path, string held)
    {
        var now = rig.Cards.H.Boards.Slice.Clock.GetUtcNow();
        switch (held)
        {
            case "the agent runs":
                rig.Launches.Set(_launch, path, now.AddDays(-3), endedAt: null);
                return true;
            case "the agent was asked for":
                rig.Launches.Set(_launch, path, now.AddDays(-3), endedAt: null, LaunchState.Requested);
                return true;
            case "a later agent resumed in it":
                rig.Launches.Set(_later, path, now, endedAt: null);
                return true;
            case "nobody knows the agent":
                rig.Launches.Forget(_launch);
                return true;
            case "the collector sees a session in it":
                rig.Sessions = rig.Seen(path);
                return true;
            case "the agent ended an hour ago":
                rig.Launches.Set(_launch, path, now.AddDays(-3), now.AddHours(-1));
                return true;
            default:
                return false;
        }
    }

    private static async Task HoldByWork(BoardSettleRig rig, string path, string held)
    {
        switch (held)
        {
            case "a file git does not know":
                await BoardSettleRig.Write(path, "notes.txt");
                break;
            case "an open pull request from its branch":
                _ = rig.Forge.Add(BoardSettleRig.Api, 7, LaunchFolders.Branch(_launch), new string('a', 40));
                break;
            case "an open pull request under another name":
                _ = await rig.Trees.Repo.Git("update-ref", "refs/remotes/origin/feat/published", await Commit(rig, path));
                _ = rig.Forge.Add(BoardSettleRig.Api, 7, "feat/published", new string('a', 40));
                break;
            case "the forge does not answer":
                rig.Forge.GetFailuresByRepo["acme/api"] = SindriErrors.ApiTimeout.With("the forge is down");
                break;
            case "a card in work shows the agent":
                await LinkSession(rig, await rig.Cards.Card("a"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(held), held, "no such case");
        }
    }
}
