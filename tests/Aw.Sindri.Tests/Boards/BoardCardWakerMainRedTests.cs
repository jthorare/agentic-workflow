using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A check that the base branch fails too wakes no agent (issue 6950).</summary>
public sealed class BoardCardWakerMainRedTests
{
    private const string Tip = "ba5e111";
    private const string OtherTip = "ba5e222";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_check_the_base_branch_fails_too_wakes_nobody_and_the_card_says_so_and_the_run_asks_again()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        Red(rig, Tip, "build");
        Base(rig, Tip, "build", "lint");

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
        Red(rig, Tip, head.Split(','));
        Base(rig, Tip, onBase.Split(',', StringSplitOptions.RemoveEmptyEntries));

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
        var pull = Red(rig, Tip, "build");
        Base(rig, Tip, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        pull.BaseSha = OtherTip;
        Base(rig, OtherTip);
        var woken = (await rig.Wake(run)).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
        Assert.Equal(BoardAutoMoveReasons.MainRedOver, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    [Fact]
    public async Task One_base_tip_is_read_once()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        Red(rig, Tip, "build");
        Base(rig, Tip, "build");
        var run = await rig.EventRun();

        _ = await rig.Wake(run);
        _ = await rig.Wake(run);

        _ = Assert.Single(rig.Forge.Calls, static c => string.Equals(c, "ChecksAt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_conflict_does_not_wait_behind_a_run_that_waits_for_the_base()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = Red(rig, Tip, "build");
        pull.Mergeable = false;
        Base(rig, Tip, "build");
        _ = await rig.Wake(await rig.EventRun());
        rig.Later();

        var woken = (await rig.WakeConflict(await rig.ConflictRun())).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
    }

    [Fact]
    public async Task A_card_that_waits_keeps_waiting_while_the_new_base_tip_is_still_running()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = Red(rig, Tip, "build");
        Base(rig, Tip, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        pull.BaseSha = OtherTip;
        rig.Forge.CommitChecks[OtherTip] = new PullChecks(PullChecksState.Pending, OtherTip, [], Passed: 0, Pending: 2);
        var woken = (await rig.Wake(run)).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
    }

    // why: on a quiet base branch a rerun on the same commit is the only thing that changes
    [Fact]
    public async Task A_rerun_that_turns_the_same_base_tip_green_is_seen_after_five_minutes()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        _ = Red(rig, Tip, "build");
        Base(rig, Tip, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        Base(rig, Tip);
        rig.Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        var woken = (await rig.Wake(run)).Value;

        Assert.NotEqual(BoardWakeBranch.Skip, woken.Branch);
    }

    [Fact]
    public async Task After_twelve_hours_the_card_says_that_nobody_was_told()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = Red(rig, Tip, "build");
        Base(rig, Tip, "build");
        var run = await rig.EventRun();
        _ = await rig.Wake(run);

        rig.Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromHours(12));
        _ = await rig.Wake(run);

        Assert.Equal(BoardAutoMoveReasons.MainRedGaveUp, (await rig.Cards.Row(card)).AutoMove?.Reason);
    }

    private static FakePull Red(BoardWakeRig rig, string tip, params string[] failing)
    {
        var pull = rig.OnForge();
        pull.BaseSha = tip;
        foreach (var check in failing)
        {
            pull.FailingChecks.Add(check);
        }

        return pull;
    }

    private static void Base(BoardWakeRig rig, string tip, params string[] failing) =>
        rig.Forge.CommitChecks[tip] = new PullChecks(failing.Length > 0 ? PullChecksState.Failing : PullChecksState.Passing, tip, failing, Passed: 1, Pending: 0);
}
