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
