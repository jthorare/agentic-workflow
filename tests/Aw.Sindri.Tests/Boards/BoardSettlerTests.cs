using System.Diagnostics;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What settling a merged card does to its worktrees and its column, over a real git repo (boards spec REQ-9, REQ-10): never forced, a tree that stays is named, and finished by a retry.</summary>
[Lane(TestLane.Integration)]
public sealed class BoardSettlerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_dirty_or_unpushed_tree_stays_on_disk_and_the_answer_names_it(bool dirty)
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        if (dirty)
        {
            await File.WriteAllTextAsync(Path.Combine(tree.Path, "notes.txt"), "work", Token);
        }
        else
        {
            await WorktreeRig.Commit(tree.Path);
        }

        var kept = await rig.Settle(run, card);

        await SettledButKept(rig, card, kept, tree.Path);
    }

    [Fact]
    public async Task A_tracked_tree_with_a_bisect_under_way_stays_and_the_card_names_it()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        await TempGitRepo.GitIn(tree.Path, "bisect", "start");

        var settled = await rig.Settle(run, card);

        await SettledButKept(rig, card, settled, tree.Path);
        Assert.Contains("a bisect is under way", Assert.Single(settled.Value.Kept), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".env", ".env")]
    [InlineData("out/report.md", "out/")]   // git names the ignored folder, not the file in it
    public async Task A_tracked_tree_with_an_ignored_file_stays_and_the_card_names_the_tree_and_the_file(string file, string named)
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        await rig.Ignore(".env", "out/");
        await BoardSettleRig.Write(tree.Path, file);

        var settled = await rig.Settle(run, card);

        await SettledButKept(rig, card, settled, tree.Path);
        var note = Assert.Single((await rig.Cards.H.Detail(card)).History, l => string.Equals(l.Target, "evidence:" + tree.Path, StringComparison.Ordinal));
        Assert.Contains(named, note.From, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tracked_tree_with_an_agent_in_a_folder_of_it_stays_and_the_card_names_the_agent()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        rig.Sessions = rig.Seen(Path.Combine(tree.Path, "src"));

        var settled = await rig.Settle(run, card);

        await SettledButKept(rig, card, settled, tree.Path);
        var note = Assert.Single((await rig.Cards.H.Detail(card)).History, l => string.Equals(l.Target, "evidence:" + tree.Path, StringComparison.Ordinal));
        Assert.Contains("claude-code/s-1", note.From, StringComparison.Ordinal);
    }

    // why a link: the agent's folder is named through one (macOS names every temp folder so), and a folder that is gone or can't be read has no real path of its own
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_tracked_tree_stays_when_the_agents_folder_in_it_is_named_through_a_link_and_is_gone_or_cant_be_read(bool made)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the folder's mode is a Unix one");
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        var link = tree.Path + "-link";
        var folder = Path.Combine(tree.Path, "work");
        _ = Directory.CreateSymbolicLink(link, tree.Path);
        if (made && !OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(folder);
            File.SetUnixFileMode(folder, UnixFileMode.None);
        }

        rig.Sessions = rig.Seen(Path.Combine(link, "work"));

        try
        {
            var settled = await rig.Settle(run, card);

            await SettledButKept(rig, card, settled, tree.Path);
            Assert.Contains("claude-code/s-1", Assert.Single(settled.Value.Kept), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder) && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            File.Delete(link);   // why not Directory.Delete: it throws for a link whose folder is gone, and hides the assertion
        }
    }

    [Fact]
    public async Task A_clean_tracked_tree_that_a_process_works_in_stays_and_the_answer_says_so()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS(), "the process look is Linux's and macOS's");
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        using var holder = Process.Start(new ProcessStartInfo("sleep", ["60"]) { WorkingDirectory = tree.Path, UseShellExecute = false })!;   // why: Start returns a process for a command it found

        try
        {
            var settled = await rig.Settle(run, card);

            await SettledButKept(rig, card, settled, tree.Path);
            Assert.Contains("still works in", Assert.Single(settled.Value.Kept), StringComparison.Ordinal);
        }
        finally
        {
            holder.Kill();
            await holder.WaitForExitAsync(Token);
        }
    }

    [Fact]
    public async Task A_file_that_appears_after_the_settle_looked_still_keeps_a_tracked_tree()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        await rig.Ignore(".env");
        rig.Trees.LateFile = ".env";

        var settled = await rig.Settle(run, card);

        await SettledButKept(rig, card, settled, tree.Path);
        Assert.True(File.Exists(Path.Combine(tree.Path, ".env")));
    }

    [Fact]
    public async Task A_tracked_tree_whose_only_ignored_files_are_build_output_is_removed()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        await rig.Ignore("bin/", "node_modules/");
        await BoardSettleRig.Write(tree.Path, "src/bin/app.dll");
        await BoardSettleRig.Write(tree.Path, "node_modules/left-pad/index.js");

        var settled = (await rig.Settle(run, card)).Value;

        Assert.Empty(settled.Kept);
        _ = Assert.Single(settled.Removed);
        Assert.False(Directory.Exists(tree.Path));
    }

    [Theory]
    [InlineData("open")]
    [InlineData("closed")]
    [InlineData("source down")]
    public async Task A_start_by_hand_is_refused_until_a_stored_record_says_the_pr_merged(string record)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var run = await rig.Run(BoardSettleRig.ManualStart(card));
        var tree = await rig.Tree();
        Stored(rig, record);

        var refused = await rig.Settle(run, card);

        await Untouched(rig, card, refused.IsError ? refused.Error : null, SindriErrors.GraphBlockFailed.Code);
        Assert.True(Directory.Exists(tree.Path));
    }

    // why: the merge event starts the run at once; the stored PR record only learns of the merge at the next GitHub sync (issue 5849)
    [Theory]
    [InlineData("open")]
    [InlineData("source down")]
    public async Task The_merge_event_settles_the_card_before_the_stored_record_says_merged(string record)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var tree = await rig.Tree("feat/squashed");
        var head = await rig.Trees.SquashMerge(tree.Path, "feat/squashed", Token);
        var run = await rig.Run(BoardSettleRig.PullEvent(headSha: head));
        Stored(rig, record);

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.False(Directory.Exists(tree.Path));
        Assert.Equal("Done", await rig.Column(card));
    }

    [Fact]
    public async Task A_record_that_says_closed_without_a_merge_is_not_overruled_by_the_event()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        Stored(rig, "closed");

        var refused = await rig.Settle(run, card);

        await Untouched(rig, card, refused.IsError ? refused.Error : null, SindriErrors.GraphBlockFailed.Code);
    }

    private static void Stored(BoardSettleRig rig, string record)
    {
        rig.Pulls.Trusted = !string.Equals(record, "source down", StringComparison.Ordinal);
        rig.Pulls.Set(BoardSettleRig.Pr, string.Equals(record, "closed", StringComparison.Ordinal) ? false : null);
    }

    [Fact]
    public async Task A_hands_off_card_keeps_its_tree_and_its_column()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        _ = (await rig.Cards.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;

        var refused = await rig.Settle(run, card);

        await Untouched(rig, card, refused.IsError ? refused.Error : null, SindriErrors.CardHandsOff.Code);
        Assert.True(Directory.Exists(tree.Path));
    }

    [Fact]
    public async Task An_owners_write_waits_until_the_card_is_settled()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        Task<Result<string>>? write = null;
        var early = true;
        rig.Pulls.Reading = () =>
        {
            write = rig.Cards.Gate.Owner(card, async _ => Results.Success(await rig.Column(card)), Token).AsTask();
            early = write.IsCompleted;
        };

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.False(early);
        Assert.NotNull(write);
        Assert.Equal("Done", (await write).Value);
    }

    [Fact]
    public async Task A_tree_somebody_else_removed_while_git_deleted_another_one_counts_as_gone_and_the_card_is_settled()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        _ = await rig.Tree("feat/one");
        _ = await rig.Tree("feat/two");
        var records = await rig.Trees.Registry.List(Token);
        rig.Trees.BeforeGitRemove = async (folder, _) =>
        {
            rig.Trees.BeforeGitRemove = null;   // while git deletes the first tree, a person removes the other one
            Assert.True((await rig.Trees.Removal.Remove(records.Single(w => !string.Equals(w.Path, folder, StringComparison.Ordinal)), Token)).IsSuccess);
        };

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.ToString() : null);
        _ = Assert.Single(settled.Value.Removed);   // it names only what it removed itself
        Assert.Equal("Done", await rig.Column(card));
        Assert.Empty(await rig.Trees.Registry.List(Token));
    }

    [Fact]
    public async Task A_card_with_no_worktree_left_is_settled()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);

        var settled = (await rig.Settle(run, card)).Value;

        Assert.Empty(settled.Removed);
        Assert.True(settled.Changed);
        Assert.Equal("Done", await rig.Column(card));
    }

    [Fact]
    public async Task A_settler_without_the_writer_lease_fails_before_removing_any_worktree()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        var held = rig.Cards.H.Boards.Slice.Held;
        var grant = held.Current!;
        held.Clear();

        var stopped = await rig.Settle(run, card);

        Assert.True(stopped.IsError);
        Assert.Equal(SindriErrors.NotRunning.Code, stopped.Error.Code);
        Assert.True(Directory.Exists(tree.Path));
        _ = Assert.Single(await rig.Trees.Registry.List(Token));
        Assert.NotEqual("Done", await rig.Column(card), StringComparer.Ordinal);
        held.Hold(grant);
    }

    [Fact]
    public async Task A_retry_after_a_stop_between_the_removal_and_the_move_finishes_once()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        // why: simulates a process crash right after the worktree was removed and before the card moved
        _ = (await rig.Trees.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value)).Value;
        Assert.False(Directory.Exists(tree.Path));
        Assert.NotEqual("Done", await rig.Column(card), StringComparer.Ordinal);

        var retried = (await rig.Settle(run, card)).Value;
        var again = (await rig.Settle(run, card)).Value;

        Assert.Empty(retried.Removed);
        Assert.True(retried.Changed);
        Assert.False(again.Changed);
        Assert.Equal(1, rig.Moves);
        Assert.Equal("Done", await rig.Column(card));
    }

    // why: the ignored files of a folder that is gone can't be listed by git, so this also holds the inspector's empty answer for it (issue 6047)
    [Fact]
    public async Task A_tree_whose_folder_is_gone_only_loses_its_record()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        Directory.Delete(tree.Path, recursive: true);

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.Empty(await rig.Trees.Registry.List(Token));
        Assert.Equal("Done", await rig.Column(card));
    }

    [Fact]
    public async Task Trees_of_another_card_or_another_pr_or_a_recreated_branch_stay()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var own = await rig.Tree("feat/own", pr: null, card);
        var otherPr = await rig.Tree("feat/other-pr", BoardSettleRig.OtherPr);
        var otherCard = await rig.Tree("feat/other-card", BoardSettleRig.Pr, BoardCardId.From("card-other"));
        var sameCardOtherPr = await rig.Tree("feat/same-card-other-pr", BoardSettleRig.OtherPr, card);
        var recreated = (await rig.Trees.Create(WorktreeRig.Human(), "feat/recreated-new")).Value;
        await rig.Cards.H.Record(
            EventTypes.WorktreeTracked,
            new WorktreeTracked(recreated.WorktreeId!.Value, "acme/api", recreated.Path, "feat/recreated-old", Session: null, card, BoardSettleRig.Pr),
            "test.tracked:" + recreated.WorktreeId.Value.Value);

        var settled = (await rig.Settle(run, card)).Value;

        // why: the manager gives every tree it makes an id
        Assert.Equal([own.WorktreeId!.Value.Value], settled.Removed, StringComparer.Ordinal);
        Assert.False(Directory.Exists(own.Path));
        Assert.True(Directory.Exists(otherPr.Path));
        Assert.True(Directory.Exists(otherCard.Path));
        Assert.True(Directory.Exists(sameCardOtherPr.Path));
        Assert.True(Directory.Exists(recreated.Path));
    }

    [Fact]
    public async Task A_clean_squash_merged_tree_at_the_merged_prs_head_is_removed_and_settled()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree("feat/squashed");
        var head = await rig.Trees.SquashMerge(tree.Path, "feat/squashed", Token);
        rig.Pulls.Set(BoardSettleRig.Pr, merged: true, head);

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        // why: the manager gives every tree it makes an id
        Assert.Equal([tree.WorktreeId!.Value.Value], settled.Value.Removed, StringComparer.Ordinal);
        Assert.False(Directory.Exists(tree.Path));
        Assert.Empty(await rig.Trees.Registry.List(Token));
        Assert.Equal("Done", await rig.Column(card));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_squash_merged_tree_that_is_dirty_or_has_a_commit_after_the_merge_is_kept_and_named(bool dirty)
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree("feat/squashed");
        var mergedHead = await rig.Trees.SquashMerge(tree.Path, "feat/squashed", Token);
        rig.Pulls.Set(BoardSettleRig.Pr, merged: true, mergedHead);
        if (dirty)
        {
            await File.WriteAllTextAsync(Path.Combine(tree.Path, "extra.txt"), "untracked", Token);
        }
        else
        {
            await WorktreeRig.Commit(tree.Path);
        }

        var kept = await rig.Settle(run, card);

        await SettledButKept(rig, card, kept, tree.Path);
    }

    [Fact]
    public async Task A_tree_with_a_commit_after_the_merge_that_a_process_works_in_is_kept_and_named()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS(), "the process look is Linux's and macOS's");
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree("feat/squashed");
        rig.Pulls.Set(BoardSettleRig.Pr, merged: true, await rig.Trees.SquashMerge(tree.Path, "feat/squashed", Token));
        await WorktreeRig.Commit(tree.Path);
        var head = await TempGitRepo.GitOut(tree.Path, "rev-parse", "HEAD");
        using var holder = Process.Start(new ProcessStartInfo("sleep", ["60"]) { WorkingDirectory = tree.Path, UseShellExecute = false })!;   // why: Start returns a process for a command it found

        try
        {
            var held = await rig.Settle(run, card);

            await SettledButKept(rig, card, held, tree.Path);
            Assert.Equal(head, await TempGitRepo.GitOut(tree.Path, "rev-parse", "HEAD"));
        }
        finally
        {
            holder.Kill();
            await holder.WaitForExitAsync(Token);
        }
    }

    [Fact]
    public async Task A_damaged_worktree_registry_refuses_with_SND_WT_009_and_does_not_settle_the_card()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();
        await File.WriteAllTextAsync(rig.Trees.RegistryFile, "{damaged", Token);

        var refused = await rig.Settle(run, card);

        await Untouched(rig, card, refused.IsError ? refused.Error : null, SindriErrors.WorktreeRegistryUnusable.Code);
        Assert.True(Directory.Exists(tree.Path));
    }

    [Fact]
    public async Task Settle_by_pr_resolves_card_case_insensitively_archives_it_and_returns_null_for_untracked_prs()
    {
        using var rig = await BoardSettleRig.Start();
        var (card, run) = await Ready(rig);
        var tree = await rig.Tree();

        var unmatched = await rig.Settler().SettleByPr(run, "acme/api#999", Token);
        var settled = await rig.Settler().SettleByPr(run, "Acme/Api#42", Token);

        Assert.True(unmatched.IsSuccess);
        Assert.Null(unmatched.Value);
        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.NotNull(settled.Value);
        Assert.Equal((card, "Done", true), (settled.Value.Card, settled.Value.Column, settled.Value.Changed));
        Assert.False(Directory.Exists(tree.Path));
        var row = await rig.Cards.Row(card);
        Assert.Equal(("Done", true), (row.Column, row.Archived));

        var reopened = await rig.Cards.H.Cards().Reopen(new BoardCardReopening(card, "Reverted by acme/api#99", "acme/api#99"), Token);
        Assert.True(reopened.IsSuccess, reopened.IsError ? reopened.Error.Message : null);
        var afterReopen = await rig.Cards.Row(card);
        Assert.Equal(("In Progress", false), (afterReopen.Column, afterReopen.Archived));
    }

    private static async Task<(BoardCardId Card, WorkflowRunId Run)> Ready(BoardSettleRig rig)
    {
        await rig.Activate();
        return (await rig.Card(), await rig.Run(BoardSettleRig.PullEvent()));
    }

    // the card is done; the tree and its record stay and the answer names the tree
    private static async Task SettledButKept(BoardSettleRig rig, BoardCardId card, Result<BoardSettled> settled, string path)
    {
        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.Empty(settled.Value.Removed);
        Assert.Contains(path, Assert.Single(settled.Value.Kept), StringComparison.Ordinal);
        Assert.True(Directory.Exists(path));
        _ = Assert.Single(await rig.Trees.Registry.List(Token));
        Assert.Equal("Done", await rig.Column(card));
    }

    private static async Task Untouched(BoardSettleRig rig, BoardCardId card, Error? error, string code)
    {
        Assert.Equal(code, error?.Code);
        Assert.NotEqual("Done", await rig.Column(card), StringComparer.Ordinal);
        Assert.Equal(0, rig.Moves);
    }
}
