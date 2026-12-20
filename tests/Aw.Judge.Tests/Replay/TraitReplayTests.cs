using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Replay;

// The trait-check half of the replay suite. It runs the real service over a temp git repo, so it is an integration test.
[Lane(TestLane.Integration)]
public sealed class TraitReplayTests
{
    [Fact]
    public async Task TraitCheck_replay_matches_every_calibrated_report()
    {
        var matrix = await GateReplay.TraitChecks(TestContext.Current.CancellationToken);

        // Calibrated (PR 4): every mode reports from p=0.8 and only block traits count in Stop mode.
        Assert.Empty(matrix.Misses());
        Assert.Equal(1.0, matrix.InterruptRecall);
    }
}
