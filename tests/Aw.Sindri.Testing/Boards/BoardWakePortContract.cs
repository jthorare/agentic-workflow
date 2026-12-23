using Aw.Sindri.Core.Graph.Blocks;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The contract every <c language="text">IBoardWakePort</c> honours (issue 5979): a red pull request wakes its card's agent, starts one when none runs, and wakes nobody without a card or for a hands-off card.</summary>
public abstract class BoardWakePortContract
{
    /// <summary>A fresh port over one pull request.</summary>
    /// <param name="seed">What its card looks like.</param>
    /// <returns>The port, the ask and the card.</returns>
    protected abstract ValueTask<BoardWakeFixture> Create(BoardWakeCase seed);

    /// <summary>A running agent is told, so no second one starts.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_running_agent_of_the_card_is_told() => Leaves(new BoardWakeCase(AgentRunning: true), BoardWakeBranch.Told);

    /// <summary>The agent ended, so the workflow starts one.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_card_with_no_agent_gets_one() => Leaves(new BoardWakeCase(), BoardWakeBranch.Start);

    /// <summary>The owner took the card out of automation.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_hands_off_card_wakes_nobody() => Leaves(new BoardWakeCase(HandsOff: true, AgentRunning: true), BoardWakeBranch.Skip);

    /// <summary>A person's own pull request.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_pull_request_without_a_card_wakes_nobody() => Leaves(new BoardWakeCase(HasCard: false), BoardWakeBranch.Skip);

    private async Task Leaves(BoardWakeCase seed, BoardWakeBranch branch)
    {
        var f = await Create(seed);

        var woken = await f.Port.Wake(f.Ask, TestContext.Current.CancellationToken);

        Expect.True(woken.IsSuccess);
        Expect.Equal(branch, woken.Value.Branch);
        Expect.Equal(f.Card, woken.Value.Card);
        Expect.True(woken.Value.Reason.Length > 0);
    }
}
