using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>One agent per red pull request, and once per commit (issue 5979): what the runs and agents of a card mean for a red event.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerTests
{
    [Fact]
    public async Task The_agent_of_the_cards_run_gets_one_line_that_names_the_pull_request_and_the_commit()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.Agent(await rig.StageRun(card, "build"), "build");

        var woken = await rig.Red();

        Assert.Equal(BoardWakeBranch.Told, woken.Value.Branch);
        var sent = Assert.Single(rig.Replies.Sent);
        Assert.Equal(card.Value, sent.Card);
        Assert.Contains(BoardWakeRig.Pr, sent.Text, StringComparison.Ordinal);
        Assert.Contains(BoardWakeRig.Sha, sent.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(sent.Text, char.IsControl);   // a terminal takes one line
    }

    // The reply path never sends one id twice, so a step the engine runs again must ask with the same id.
    [Fact]
    public async Task The_same_run_asks_with_the_same_reply_id_and_another_run_with_another_one()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        var run = await rig.EventRun();

        _ = await rig.Wake(run);
        _ = await rig.Wake(run);
        await rig.End(run, BoardWakeBranch.Told);
        _ = await rig.Red(BoardWakeRig.OtherSha);

        Assert.Equal(3, rig.Replies.Sent.Count);
        Assert.Equal(rig.Replies.Sent[0].Reply, rig.Replies.Sent[1].Reply);
        Assert.NotEqual(rig.Replies.Sent[0].Reply, rig.Replies.Sent[2].Reply, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("champion")]
    [InlineData("wait_ci")]
    public async Task A_stage_run_that_works_on_the_checks_is_left_alone(string step)
    {
        using var rig = await BoardWakeRig.Start();
        var run = await rig.StageRun(await rig.Card(), step);
        await rig.Agent(run, step);

        var woken = await rig.Red();

        Assert.Equal(BoardWakeBranch.Skip, woken.Value.Branch);
        Assert.Empty(rig.Replies.Sent);
    }

    [Fact]
    public async Task A_stage_run_between_two_agents_gets_no_second_agent()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.StageRun(await rig.Card(), "build");

        Assert.Equal(BoardWakeBranch.Skip, (await rig.Red()).Value.Branch);
    }

    [Theory]
    [InlineData(BoardWakeBranch.Start, BoardWakeBranch.Skip)]
    [InlineData(BoardWakeBranch.Told, BoardWakeBranch.Skip)]
    [InlineData(BoardWakeBranch.Skip, BoardWakeBranch.Start)]   // nobody was woken, so a check that ends red again still counts
    public async Task A_commit_wakes_an_agent_once(BoardWakeBranch before, BoardWakeBranch now)
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        await rig.End(await rig.EventRun(), before);

        Assert.Equal(now, (await rig.Red()).Value.Branch);
    }

    [Fact]
    public async Task A_new_commit_wakes_an_agent_again()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        await rig.End(await rig.EventRun(), BoardWakeBranch.Start);

        Assert.Equal(BoardWakeBranch.Start, (await rig.Red(BoardWakeRig.OtherSha)).Value.Branch);
    }

    [Fact]
    public async Task Of_two_open_runs_for_one_pull_request_only_the_first_starts_an_agent()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var first = await rig.EventRun();
        var second = await rig.EventRun(BoardWakeRig.OtherSha);

        Assert.Equal(BoardWakeBranch.Skip, (await rig.Wake(second, BoardWakeRig.OtherSha)).Value.Branch);
        Assert.Equal(BoardWakeBranch.Start, (await rig.Wake(first)).Value.Branch);
    }

    [Fact]
    public async Task An_agent_whose_terminal_takes_no_input_fails_the_step_and_starts_no_second_agent()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.Terminal.TakesInput = false;

        var woken = await rig.Red();

        Assert.True(woken.IsError);
        Assert.Empty(rig.Replies.Sent);
    }
}
