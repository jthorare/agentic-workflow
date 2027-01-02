using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A check that the base branch fails too wakes no agent (issue 6950).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerMainRedTests
{
    private const string Main = "main";
    private const string OldBase = "ba5e111";

    [Fact]
    public async Task A_check_the_base_branch_fails_too_wakes_nobody_and_the_card_says_so_and_the_run_asks_again()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build", "lint");

        var woken = (await rig.Red()).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
        Assert.Equal(BoardAutoMoveReasons.MainRed, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    [Theory]
    [InlineData("build", "lint")]
    [InlineData("build,test", "build")]
    [InlineData("build", "")]
    public async Task A_check_that_is_not_known_to_fail_on_the_base_wakes_as_before(string head, string onBase)
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, head.Split(','));
        Base(rig, onBase.Split(',', StringSplitOptions.RemoveEmptyEntries));

        var woken = (await rig.Red()).Value;

        Assert.False(woken.AskAgain);
        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
        Assert.Null((await rig.Cards.Row(card)).AutoMove);
    }

    [Fact]
    public async Task The_agent_hears_it_once_the_base_passes_and_the_card_says_that()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        Branch(rig, Commit("bbb2222", Run("build", "success")), Commit("aaa1111", Run("build", "failure")));
        Later(rig);
        var woken = (await rig.Wake(run)).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
        Assert.Equal(BoardAutoMoveReasons.MainRedOver, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    [Fact]
    public async Task The_base_branch_is_read_once_in_five_minutes()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();

        _ = await rig.Wake(run);
        _ = await rig.Wake(run);

        _ = Assert.Single(rig.Forge.Calls, static c => string.Equals(c, "RecentChecks", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_conflict_does_not_wait_behind_a_run_that_waits_for_the_base()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = Red(rig, "build");
        pull.Mergeable = false;
        Base(rig, "build");
        _ = await rig.Wake(await rig.EventRun());
        rig.Later();

        var woken = (await rig.WakeConflict(await rig.ConflictRun())).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
    }

    [Fact]
    public async Task A_comment_does_not_wait_behind_a_run_that_waits_for_the_base()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        _ = Red(rig, "build");
        Base(rig, "build");
        _ = await rig.Wake(await rig.EventRun());
        rig.Later();

        var woken = (await rig.Comment()).Value;

        Assert.Equal(BoardWakeBranch.Told, woken.Branch);
    }

    [Fact]
    public async Task A_card_that_waits_keeps_waiting_while_the_new_base_tip_is_still_running()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        Branch(rig, Commit("bbb2222", Run("build", "pending")), Commit("aaa1111", Run("build", "failure")));
        Later(rig);
        var woken = (await rig.Wake(run)).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
    }

    [Fact]
    public async Task A_card_that_waits_keeps_waiting_while_the_base_cant_be_read()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        rig.Forge.RecentFailure = SindriErrors.ViewsStalled.With("down");
        Later(rig);
        var woken = (await rig.Wake(run)).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
        Assert.Equal(BoardAutoMoveReasons.MainRed, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    // why the restart and the unread base: a new process knows only the ledger, and a card that was told does not go back to waiting
    [Fact]
    public async Task A_card_told_that_the_base_is_green_does_not_wait_for_it_again()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);
        Branch(rig, Commit("bbb2222", Run("build", "success")), Commit("aaa1111", Run("build", "failure")));
        Later(rig);
        _ = await rig.Wake(run);

        rig.Restart();
        var again = (await rig.Wake(run)).Value;
        rig.Restart();
        rig.Forge.RecentFailure = SindriErrors.ViewsStalled.With("down");
        var unread = (await rig.Wake(run)).Value;

        Assert.Equal((false, false), (again.AskAgain, unread.AskAgain));
        Assert.Equal(BoardAutoMoveReasons.MainRedOver, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    [Fact]
    public async Task A_first_look_at_a_base_that_cant_be_read_wakes()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        rig.Forge.RecentFailure = SindriErrors.ViewsStalled.With("down");

        var woken = (await rig.Red()).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
        Assert.Null((await rig.Cards.Row(card)).AutoMove);
    }

    [Fact]
    public async Task After_the_base_passed_the_agent_gets_one_message_also_after_a_restart()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.Agent(await rig.StageRun(card, "build"), "build");
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);
        Assert.Empty(rig.Live.Messages);
        Branch(rig, Commit("bbb2222", Run("build", "success")));
        Later(rig);

        Assert.Equal(BoardWakeBranch.Told, (await rig.Wake(run)).Value.Branch);
        await rig.End(run, BoardWakeBranch.Told);
        rig.Restart();
        var again = (await rig.Wake(await rig.EventRun())).Value;

        Assert.Equal(BoardWakeBranch.Skip, again.Branch);
        _ = Assert.Single(rig.Live.Messages);
    }

    // why: on a quiet base branch a rerun on the same commit is the only thing that changes
    [Fact]
    public async Task A_rerun_that_turns_the_same_base_tip_green_is_seen_after_five_minutes()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        Branch(rig, Commit("bbb2222", Run("build", "success")), Commit("aaa1111", Run("build", "failure")));
        Later(rig);
        var woken = (await rig.Wake(run)).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
    }

    [Fact]
    public async Task After_twelve_hours_the_card_says_that_nobody_was_told()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        rig.Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromHours(12));
        _ = await rig.Wake(run);

        Assert.Equal(BoardAutoMoveReasons.MainRedGaveUp, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    [Fact]
    public async Task The_cards_line_names_the_commit_of_the_base_that_was_read()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Branch(rig, Commit("ccc33334444"), Commit("bbb22223333", Run("build", "failure")));

        _ = await rig.Red();

        Assert.Equal("The base branch fails the same checks (commit bbb2222), so this waits for it.", (await rig.Cards.Row(card)).AutoMove?.Text);
    }

    // why: the line speaks about the newest commit, and this one is red for a reason of its own
    [Fact]
    public async Task A_newer_red_commit_that_the_base_does_not_fail_takes_the_waiting_line_away()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        var pull = Red(rig, "build");
        Base(rig, "build");
        var older = await rig.EventRun();
        _ = await rig.Wake(older);
        // why: the older run ends when the head has moved on, and the newer one waits for that
        await rig.End(older, BoardWakeBranch.Skip);

        pull.HeadSha = "feed5678";
        pull.FailingChecks.Clear();
        pull.FailingChecks.Add("test");
        _ = await rig.Red("feed5678");

        Assert.Null((await rig.Cards.Row(card)).AutoMove);
    }

    [Theory]
    [InlineData("green", null)]
    [InlineData("red", BoardAutoMoveReasons.MainRed)]
    public async Task Only_green_checks_take_the_waiting_line_away(string conclusion, string? line)
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        _ = await rig.Red();

        await rig.Cards.H.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/api", 42, "checks", "d-1", conclusion), "test.pr-observed:" + conclusion);

        Assert.Equal(line, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    // why: a rerun turns a green commit red again, and the card must say again that it waits
    [Fact]
    public async Task The_line_comes_back_when_the_same_commit_turns_red_again_after_green_checks()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var first = await rig.EventRun();
        _ = await rig.Wake(first);
        await rig.End(first, BoardWakeBranch.Skip);
        await Green(rig, "d-1");
        Assert.Null((await rig.Cards.Row(card)).AutoMove);

        var woken = (await rig.Red()).Value;

        Assert.True(woken.AskAgain);
        Assert.Equal(BoardAutoMoveReasons.MainRed, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    [Fact]
    public async Task The_line_comes_back_a_second_time_too()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        foreach (var delivery in (string[])["d-1", "d-2"])
        {
            await rig.End(run, BoardWakeBranch.Skip);
            await Green(rig, delivery);
            run = await rig.EventRun();
            _ = await rig.Wake(run);

            Assert.Equal(BoardAutoMoveReasons.MainRed, (await rig.Cards.Row(card)).AutoMove?.Reason);
        }
    }

    [Fact]
    public async Task A_rerun_starts_no_new_twelve_hours()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var first = await rig.EventRun();
        _ = await rig.Wake(first);
        await rig.End(first, BoardWakeBranch.Skip);
        await Green(rig, "d-1");

        rig.Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromHours(12));
        _ = await rig.Red();

        Assert.Equal(BoardAutoMoveReasons.MainRedGaveUp, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    // why: the card holds one line and the newest news wins: the next ask for the base branch must not write over a later one, and green checks take only the base's own
    [Fact]
    public async Task A_later_line_about_the_cards_turn_stays_over_the_wait_for_the_base()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);
        await rig.Cards.H.Record(EventTypes.BoardBindingSettled, new BoardBindingSettled(card, Moved: false, BoardAutoMoveReasons.WorkflowBusy, "In Progress"), "test.busy");

        Later(rig);
        _ = await rig.Wake(run);
        await Green(rig, "d-1");

        Assert.Equal(BoardAutoMoveReasons.WorkflowBusy, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    private static Task Green(BoardWakeRig rig, string delivery) =>
        rig.Cards.H.Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/api", 42, "checks", delivery, "green"), "test.pr-observed:" + delivery);

    [Fact]
    public async Task A_commit_the_forge_did_not_confirm_takes_no_line_away()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        var older = await rig.EventRun();
        _ = await rig.Wake(older);
        await rig.End(older, BoardWakeBranch.Skip);

        rig.Forge.GetFailure = SindriErrors.ViewsStalled.With("down");
        _ = await rig.Red("feed5678");

        Assert.Equal(BoardAutoMoveReasons.MainRed, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    private static void Later(BoardWakeRig rig) => rig.Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(5));

    // why: the forge keeps the base commit the pull request was last pushed against, also after the branch moved
    [Fact]
    public async Task A_card_that_waits_takes_back_the_line_of_an_older_head()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, "build");
        Base(rig, "build");
        rig.Wakes.Waiting.Add(new CardWake(card, "older", "hash", "CI is red", CardWakeState.Waiting) { EventKey = "checks:0ld" });

        _ = await rig.Red();

        Assert.Equal(["older"], rig.Wakes.Cancelled);
    }

    private static FakePull Red(BoardWakeRig rig, params string[] failing)
    {
        var pull = rig.OnForge();
        pull.BaseSha = OldBase;
        foreach (var check in failing)
        {
            pull.FailingChecks.Add(check);
        }

        return pull;
    }

    private static void Base(BoardWakeRig rig, params string[] failing) =>
        Branch(rig, Commit("aaa1111", [.. failing.Select(static name => Run(name, "failure")), Run("other", "success")]));

    private static void Branch(BoardWakeRig rig, params BranchCommitChecks[] newestFirst) => rig.Forge.BranchChecks[Main] = newestFirst;

    private static BranchCommitChecks Commit(string sha, params PullCheckRun[] runs) => new(sha, runs);

    private static PullCheckRun Run(string name, string conclusion) => new(name, "ci", conclusion, "aaa1111");
}
