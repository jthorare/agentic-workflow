using System.Diagnostics;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What happens to the worktrees of workflow runs that ended (issue 6199): a card with no PR is never settled, so these go on their own.</summary>
[Lane(TestLane.Integration)]
public sealed class EndedRunTreesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_clean_tree_of_a_succeeded_run_goes_and_its_branch_stays()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, branch) = await rig.RunTree(Trigger());

        var removed = await Pass(rig, new EndedRunKept());

        Assert.Equal(1, removed);
        Assert.False(Directory.Exists(path));
        Assert.Contains(branch, await rig.Trees.Repo.Git("branch", "--list", branch), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_clean_tree_stays_when_the_source_that_couldnt_be_read_may_hide_an_agent()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        rig.Sessions = rig.Seen(unread: "tmux");
        var kept = new EndedRunKept();

        Assert.Equal(0, await Pass(rig, kept));
        Assert.True(Directory.Exists(path));
        Assert.Contains("The tmux source couldn't be read", kept.For(path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_agent_that_was_found_is_named_before_the_source_that_couldnt_be_read()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        rig.Sessions = rig.Seen(path, unread: "tmux");
        var kept = new EndedRunKept();

        Assert.Equal(0, await Pass(rig, kept));
        Assert.Contains("claude-code/s-1", kept.For(path), StringComparison.Ordinal);
    }

    // why: a source that can't hide a session may stay unreadable for ever, and would then keep every tree
    [Fact]
    public async Task A_clean_tree_goes_when_the_source_that_couldnt_be_read_hides_no_agent()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        rig.Sessions = rig.Seen(unread: "fleet-states");

        Assert.Equal(1, await Pass(rig, new EndedRunKept()));
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task A_tree_that_a_process_works_in_stays_until_the_process_ends()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS(), "the process scan reads /proc or asks lsof");
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        var kept = new EndedRunKept();
        using var holder = Process.Start(new ProcessStartInfo("sleep", ["60"]) { WorkingDirectory = path, UseShellExecute = false })!;   // why: Start returns a process for a command it found

        try
        {
            Assert.Equal(0, await Pass(rig, kept));
            Assert.True(Directory.Exists(path));
            Assert.Contains("still works in", kept.For(path), StringComparison.Ordinal);
        }
        finally
        {
            holder.Kill();
            await holder.WaitForExitAsync(Token);
        }

        Assert.Equal(1, await Pass(rig, kept));
        Assert.False(Directory.Exists(path));
    }

    // why the second pass: what couldn't be read is read again, so a tree is not kept for ever by one failed look, or by an agent that ended during it
    [Theory]
    [InlineData("cwd", true, "can't read the folder of the agent claude-code/s-1")]
    [InlineData("claude-records", false, "(claude-records)")]
    public async Task A_tree_stays_while_a_look_could_not_read_an_agent(string unread, bool folderUnread, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        var kept = new EndedRunKept();
        rig.Sessions = rig.Seen(unread: unread, folderUnread: folderUnread);

        Assert.Equal(0, await Pass(rig, kept));
        Assert.True(Directory.Exists(path));
        Assert.Contains(reason, kept.For(path), StringComparison.Ordinal);

        rig.Sessions = rig.Seen();

        Assert.Equal(1, await Pass(rig, kept));
        Assert.False(Directory.Exists(path));
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public async Task A_tree_of_a_run_that_did_not_succeed_waits_a_day(string status)
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger(), status: status);
        var kept = new EndedRunKept();

        Assert.Equal(0, await Pass(rig, kept));
        Assert.True(Directory.Exists(path));
        Assert.Contains("kept until", kept.For(path), StringComparison.Ordinal);

        rig.Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromHours(25));
        rig.Sessions = rig.Seen();

        Assert.Equal(1, await Pass(rig, kept));
        Assert.False(Directory.Exists(path));
        Assert.Null(kept.For(path));
    }

    [Theory]
    [InlineData("a changed file", "notes.txt")]
    [InlineData("a commit nobody else holds", "push them first")]
    [InlineData("a lock set by hand", "locked")]
    [InlineData("an agent in it", "claude-code/s-1")]
    [InlineData("no look at the agents yet", "has not looked for agents")]
    [InlineData("a run that goes on", "has not ended")]
    [InlineData("a later run that continues in it", "has not ended")]
    [InlineData("a branch somebody took it for", "not on the run's branch")]
    [InlineData("a file of secrets", ".env")]
    public async Task A_tree_that_may_still_be_needed_stays_with_the_reason(string held, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        var run = CardGateRig.Run(40);
        var (path, _) = await rig.RunTree(Trigger(), ended: !string.Equals(held, "a run that goes on", StringComparison.Ordinal), madeBy: run);
        await Hold(rig, path, run.Value, held);
        var kept = new EndedRunKept();

        var removed = await Pass(rig, kept);

        Assert.Equal(0, removed);
        Assert.True(Directory.Exists(path));
        Assert.Contains(reason, kept.For(path), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("an agent in it", "claude-code/s-1")]
    [InlineData("a changed file", "notes.txt")]
    [InlineData("a later run that continues in it", "has not ended")]
    [InlineData("a branch somebody took it for", "not on the run's branch")]
    public async Task What_happens_after_the_trees_are_listed_still_keeps_one(string held, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        var run = CardGateRig.Run(40);
        var (path, _) = await rig.RunTree(Trigger(), madeBy: run);
        var kept = new EndedRunKept();
        var sessions = new InMemorySessionSnapshot();
        rig.Sessions = sessions;
        sessions.Publish(rig.Seen().Current!);
        var pass = rig.EndedRunTrees(
            inner => new Listing(inner, async () =>
            {
                if (string.Equals(held, "an agent in it", StringComparison.Ordinal))
                {
                    sessions.Publish(rig.Seen(path).Current!);
                }
                else
                {
                    await Hold(rig, path, run.Value, held);
                }
            }),
            kept);

        var removed = (await pass.Run(Token)).Value;

        Assert.Equal(0, removed);
        Assert.True(Directory.Exists(path));
        Assert.Contains(reason, kept.For(path), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, true, "can't tell which process")]
    [InlineData(true, false, "can't be listed")]
    public async Task A_check_that_cant_be_answered_keeps_the_tree(bool seesHolders, bool readsIgnored, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger());
        var kept = new EndedRunKept();

        var removed = (await rig.EndedRunTrees(inner => new Listing(inner) { Sees = seesHolders, ReadsIgnored = readsIgnored }, kept).Run(Token)).Value;

        Assert.Equal(0, removed);
        Assert.True(Directory.Exists(path));
        Assert.Contains(reason, kept.For(path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_worktree_list_says_why_a_runs_tree_stayed()
    {
        using var rig = await BoardSettleRig.Start();
        var (path, _) = await rig.RunTree(Trigger(), status: "failed");

        Assert.Equal(0, await Pass(rig, rig.Trees.Kept));

        var listed = (await rig.Trees.List(WorktreeRig.Human())).Value;
        var tree = Assert.Single(listed.Worktrees, w => string.Equals(w.Path, path, StringComparison.Ordinal));
        Assert.Contains("kept until", tree.Kept, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2d", null)]
    [InlineData("soon", "worktrees.keep_after_run")]
    public void The_wait_is_a_duration_in_the_profile(string text, string? refused)
    {
        var error = WorktreeRules.Check(new WorktreeSettings { KeepAfterRun = text });

        Assert.Equal(refused is null, error is null);
        if (refused is not null)
        {
            Assert.Contains(refused, error!.Message, StringComparison.Ordinal);
        }
    }

    private static string Trigger() => new JsonObject { ["kind"] = "manual", ["payload"] = new JsonObject(), ["by"] = "human:cli" }.ToJsonString();

    private static async Task<int> Pass(BoardSettleRig rig, EndedRunKept kept) => (await rig.EndedRunTrees(inner => new Listing(inner), kept).Run(Token)).Value;

    private static async Task Hold(BoardSettleRig rig, string path, string run, string held)
    {
        switch (held)
        {
            case "a changed file":
                await BoardSettleRig.Write(path, "notes.txt");
                break;
            case "a commit nobody else holds":
                await BoardSettleRig.Write(path, "work.txt");
                _ = await rig.Trees.Repo.Git("-C", path, "add", "work.txt");
                _ = await rig.Trees.Repo.Git("-C", path, "-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "-q", "-m", "work");
                break;
            case "a lock set by hand":
                _ = await rig.Trees.Repo.Git("worktree", "lock", path);
                break;
            case "an agent in it":
                rig.Sessions = rig.Seen(path);
                break;
            case "no look at the agents yet":
                rig.Sessions = new InMemorySessionSnapshot();
                break;
            case "a later run that continues in it":
                var trigger = new JsonObject { ["kind"] = "rerun", ["fromNode"] = "build", ["continue"] = new JsonObject { ["origin"] = run } }.ToJsonString();
                var later = CardGateRig.Run(41);
                await rig.Cards.H.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(later, CardGateRig.Workflow, 1, trigger, "human:cli", WorkflowRunMode.Live), "test.run-started:" + later.Value);
                await rig.Cards.H.Boards.CatchUp();
                break;
            case "a branch somebody took it for":
                _ = await rig.Trees.Repo.Git("-C", path, "switch", "-q", "-c", "feat/else");
                break;
            case "a file of secrets":
                await rig.Ignore(".env");
                await BoardSettleRig.Write(path, ".env");
                break;
            default:
                break;
        }
    }

    // the real inspector, with something that happens once the trees are listed, or an answer it can't give
    private sealed class Listing(IWorktreeInspector inner, Func<Task>? afterList = null) : IWorktreeInspector
    {
        public bool Sees { get; init; } = true;

        public bool ReadsIgnored { get; init; } = true;

        public bool SeesHolders => Sees;

        public async ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken)
        {
            var found = await inner.Untracked(repoRoot, tracked, cancellationToken);
            if (afterList is not null)
            {
                await afterList();
            }

            return found;
        }

        public ValueTask<IReadOnlyList<string>?> Ignored(string path, CancellationToken cancellationToken) =>
            ReadsIgnored ? inner.Ignored(path, cancellationToken) : ValueTask.FromResult<IReadOnlyList<string>?>(null);

        public ValueTask<string?> CurrentBranch(string path, CancellationToken cancellationToken) => inner.CurrentBranch(path, cancellationToken);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => inner.HeldBy(path, cancellationToken);

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Inspect(worktree, cancellationToken);

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => inner.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => inner.IsContained(root, path);

        public bool FolderExists(string path) => inner.FolderExists(path);

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Unpushed(worktree, cancellationToken);

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => inner.StatusSummary(path, cancellationToken);

        public ValueTask<IReadOnlyList<string>?> PublishedAs(string path, CancellationToken cancellationToken) => inner.PublishedAs(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => inner.HeadCommit(path, cancellationToken);
    }
}
