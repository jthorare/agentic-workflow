using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What settling a merged card does to the worktrees its workflow runs made (issue 5849). A launch makes them under the checkout's '.claude/worktrees' and tracks them nowhere.</summary>
[Lane(TestLane.Integration)]
public sealed class BoardSettleRunTreesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_clean_trees_the_cards_runs_made_go_when_its_pr_merges()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var build = await rig.RunTree(CardGateRig.Trigger(card));
        var review = await rig.RunTree(CardGateRig.Trigger(card), "review_1");
        var conflict = await rig.RunTree(BoardSettleRig.PullEvent(kind: "github.pr.conflict"), "fix");
        rig.Pulls.Set(BoardSettleRig.Pr, merged: null);   // the event starts the run before the GitHub sync stores the merge, so the merged head comes from the event
        var run = await rig.Run(BoardSettleRig.PullEvent(headSha: await rig.Trees.SquashMerge(build.Path, build.Branch, Token)));

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.True(settled.Value.Kept.Count == 0, string.Join('\n', settled.Value.Kept));   // first: a tree that stayed says why
        Assert.Equal([build.Path, review.Path, conflict.Path], settled.Value.Removed.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.False(Directory.Exists(build.Path));
        Assert.False(Directory.Exists(review.Path));
        Assert.False(Directory.Exists(conflict.Path));
        Assert.Equal("Done", await rig.Column(card));
    }

    [Theory]
    [InlineData("a changed file", "notes.txt")]
    [InlineData("a commit nobody else holds", "push them first")]
    [InlineData("a lock set by hand", "locked")]
    [InlineData("an agent in a folder of it", "claude-code/s-1")]
    [InlineData("a run that goes on", "has not ended")]
    [InlineData("a branch somebody took it for", "feat/else")]
    [InlineData("no look at the agents yet", "has not looked for agents")]
    [InlineData("a look at the agents that couldn't read tmux", "The tmux source couldn't be read")]
    [InlineData("a look at the agents two minutes ago", "has not looked for agents")]
    [InlineData("an agent's report", "out/")]   // git names the ignored folder, not the file in it
    [InlineData("a file of secrets", ".env")]
    public async Task A_runs_tree_that_may_still_be_needed_stays_and_the_answer_says_why(string held, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card), ended: !string.Equals(held, "a run that goes on", StringComparison.Ordinal));
        await Hold(rig, path, held);
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.True(Directory.Exists(path));
        Assert.Empty(settled.Value.Removed);
        var kept = Assert.Single(settled.Value.Kept);
        Assert.Contains(path, kept, StringComparison.Ordinal);
        Assert.Contains(reason, kept, StringComparison.Ordinal);
        Assert.Equal("Done", await rig.Column(card));
        var note = Assert.Single((await rig.Cards.H.Detail(card)).History, l => string.Equals(l.Target, "evidence:" + path, StringComparison.Ordinal));
        Assert.Contains(reason, note.From, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_appears_after_the_settle_looked_still_keeps_a_runs_tree()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card));
        await rig.Ignore(".env");
        rig.Trees.LateFile = ".env";
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = (await rig.Settle(run, card)).Value;

        Assert.Empty(settled.Removed);
        Assert.Contains(".env", Assert.Single(settled.Kept), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(path, ".env")));
    }

    [Fact]
    public async Task Settling_again_notes_a_kept_tree_on_the_card_once()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card));
        await WorktreeRig.Commit(path);
        var run = await rig.Run(BoardSettleRig.PullEvent());

        _ = (await rig.Settle(run, card)).Value;
        var again = (await rig.Settle(run, card)).Value;

        _ = Assert.Single(again.Kept);
        Assert.Equal(1, rig.Cards.H.Count(EventTypes.BoardCardLinked));
    }

    [Fact]
    public async Task Build_output_and_a_linked_file_do_not_keep_a_tree()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card));
        await rig.Ignore("bin/", "node_modules/", ".env", ".serena/memories/");
        await BoardSettleRig.Write(path, "src/bin/app.dll");
        await BoardSettleRig.Write(path, "node_modules/left-pad/index.js");
        _ = Directory.CreateDirectory(Path.Combine(path, ".serena", "memories"));   // empty
        _ = File.CreateSymbolicLink(Path.Combine(path, ".env"), Path.Combine(rig.Trees.Repo.Path, ".env"));
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = (await rig.Settle(run, card)).Value;

        Assert.Empty(settled.Kept);
        Assert.Equal([path], settled.Removed, StringComparer.Ordinal);
        Assert.False(Directory.Exists(path));
    }

    // 'wf-fix-2-1-7-build' is run 7 of 'fix-2', and it also starts like a tree of run 1 of 'fix' at revision 2
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_tree_whose_folder_fits_two_runs_goes_only_by_its_branch(bool onItsBranch)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var own = await rig.RunTree(CardGateRig.Trigger(card), madeBy: WorkflowRunId.Of(WorkflowSlug.From("fix"), 2, 1));
        var other = await rig.RunTree(CardGateRig.Trigger(BoardCardId.From("card-other")), ended: false, madeBy: WorkflowRunId.Of(WorkflowSlug.From("fix-2"), 1, 7));
        if (!onItsBranch)
        {
            await TempGitRepo.GitIn(other.Path, "checkout", "-q", "--detach");
        }

        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = (await rig.Settle(run, card)).Value;

        Assert.Equal([own.Path], settled.Removed, StringComparer.Ordinal);
        Assert.True(Directory.Exists(other.Path));
        if (onItsBranch)
        {
            Assert.Empty(settled.Kept);
        }
        else
        {
            Assert.Contains(other.Path, Assert.Single(settled.Kept), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_settling_runs_own_tree_is_neither_removed_nor_named()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var run = await rig.Run(BoardSettleRig.PullEvent());
        var (path, _) = await rig.RunTree(BoardSettleRig.PullEvent(), ended: false, madeBy: run);

        var settled = (await rig.Settle(run, card)).Value;

        Assert.True(Directory.Exists(path));
        Assert.Empty(settled.Removed);
        Assert.Empty(settled.Kept);
    }

    [Fact]
    public async Task A_link_to_a_tree_outside_the_worktree_folder_is_not_followed()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card));
        _ = Directory.CreateDirectory(rig.Trees.Root);
        var outside = Path.Combine(rig.Trees.Root, Path.GetFileName(path));
        _ = await rig.Trees.Repo.Git("worktree", "move", path, outside);
        _ = Directory.CreateSymbolicLink(path, outside);
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = (await rig.Settle(run, card)).Value;

        Assert.True(Directory.Exists(outside));
        Assert.Empty(settled.Removed);
        Assert.Empty(settled.Kept);
    }

    // the removal comes before the move, and the move may find the views behind; the step then runs again with the same context (issue 5977)
    [Fact]
    public async Task A_second_try_names_the_trees_the_first_one_removed()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card));
        var run = await rig.Run(BoardSettleRig.PullEvent());
        var context = BlockFakes.Context(new JsonObject { ["cardId"] = card.Value }) with { RunId = run };
        rig.WriterProgress = new Behind(rig.Cards.H.Progress());

        var first = await new BoardSettleBlock(rig.Settler()).Execute(context, Token);
        var left = context.FailureOutput?["removedWorktrees"]?.ToJsonString();
        rig.WriterProgress = null;
        var second = await new BoardSettleBlock(rig.Settler()).Execute(context, Token);

        Assert.True(first.IsError);
        Assert.Equal(SindriErrors.ViewsBehind.Code, first.Error.Code);
        Assert.False(Directory.Exists(path));
        Assert.Contains(Path.GetFileName(path), left, StringComparison.Ordinal);
        Assert.True(second.IsSuccess, second.IsError ? second.Error.Message : null);
        Assert.Equal(path, Assert.Single(Assert.IsType<JsonArray>(second.Value.Outputs["removedWorktrees"]))?.GetValue<string>());
        Assert.Equal("Done", await rig.Column(card));
    }

    [Fact]
    public async Task A_tree_a_run_of_another_card_made_is_neither_removed_nor_named()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(BoardCardId.From("card-other")));
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = (await rig.Settle(run, card)).Value;

        Assert.True(Directory.Exists(path));
        Assert.Empty(settled.Removed);
        Assert.Empty(settled.Kept);
    }

    private static async Task Hold(BoardSettleRig rig, string path, string held)
    {
        switch (held)
        {
            case "a changed file":
                await File.WriteAllTextAsync(Path.Combine(path, "notes.txt"), "work", Token);
                break;
            case "a commit nobody else holds":
                await WorktreeRig.Commit(path);
                break;
            case "a lock set by hand":
                _ = await rig.Trees.Repo.Git("worktree", "lock", path);
                break;
            case "a branch somebody took it for":
                _ = await rig.Trees.Repo.Git("-C", path, "checkout", "-q", "-b", "feat/else");
                break;
            case "an agent's report":
                await rig.Ignore("out/");
                await BoardSettleRig.Write(path, "out/report.md");
                break;
            case "a file of secrets":
                await rig.Ignore(".env");
                await BoardSettleRig.Write(path, ".env");
                break;
            default:
                HoldByAgents(rig, path, held);
                break;
        }
    }

    private static void HoldByAgents(BoardSettleRig rig, string path, string held)
    {
        switch (held)
        {
            case "an agent in a folder of it":
                rig.Sessions = rig.Seen(Path.Combine(path, "src"));
                break;
            case "no look at the agents yet":
                rig.Sessions = new InMemorySessionSnapshot();
                break;
            case "a look at the agents that couldn't read tmux":
                rig.Sessions = rig.Seen(unread: "tmux");
                break;
            case "a look at the agents two minutes ago":
                rig.Sessions = rig.Seen(age: TimeSpan.FromMinutes(2));
                break;
            default:
                break;   // the run that goes on is set up by the caller
        }
    }

    /// <summary>Views that never catch up.</summary>
    private sealed class Behind(IProjectorStatus real) : IProjectorStatus
    {
        public ViewsStatus Current => real.Current;

        public ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<Unit>>(SindriErrors.ViewsBehind.With("the views are behind"));
    }
}
