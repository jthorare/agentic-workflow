using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A failed proof of a commit goes to the card's own agent, whatever the checks say.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerProofTests
{
    [Fact]
    public async Task A_failed_proof_reaches_the_cards_agent_while_the_checks_pass()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.LinkedAgent(card);
        rig.OnForge().ChecksState = PullChecksState.Passing;
        var run = await rig.StageRun(card, "build");

        var woken = (await rig.ProofFailed(run)).Value;

        Assert.Equal((BoardWakeBranch.Told, "proof-failed:" + BoardWakeRig.Sha), (woken.Branch, woken.EventKey));
        var line = Assert.Single(rig.Live.Messages);
        Assert.Contains(BoardWakeRig.Pr + " at commit " + BoardWakeRig.Sha, line.Payload, StringComparison.Ordinal);
        Assert.Contains(run.Value, line.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_run_for_the_same_commit_sends_the_same_message()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.LinkedAgent(card);
        _ = rig.OnForge();

        _ = (await rig.ProofFailed(await rig.StageRun(card, "build"))).Value;
        _ = (await rig.ProofFailed(await rig.StageRun(card, "build"))).Value;

        Assert.Equal(2, rig.Live.Messages.Count);
        _ = Assert.Single(rig.Live.Messages.Select(static m => m.Request).Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_failed_proof_of_an_older_commit_wakes_nobody()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.LinkedAgent(card);
        _ = rig.OnForge(BoardWakeRig.OtherSha);

        Assert.Equal(BoardWakeBranch.Skip, (await rig.ProofFailed(await rig.StageRun(card, "build"))).Value.Branch);
        Assert.Empty(rig.Live.Messages);
    }

    // the event run waits for the card's open run, so a proof that waited for the event run would never end
    [Fact]
    public async Task A_failed_proof_does_not_wait_for_an_older_event_run_that_only_waits()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.LinkedAgent(card);
        rig.OnForge().ChecksState = PullChecksState.Failing;
        _ = await rig.EventRun();
        rig.Later();

        Assert.Equal(BoardWakeBranch.Told, (await rig.ProofFailed(await rig.StageRun(card, "build"))).Value.Branch);
    }
}
