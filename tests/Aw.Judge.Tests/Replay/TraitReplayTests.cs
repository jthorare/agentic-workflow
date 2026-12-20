using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Replay;

// The trait-check half of the replay suite. It runs the real service over a temp git repo, so it is an integration test.
[Lane(TestLane.Integration)]
public sealed class TraitReplayTests
{
    [Fact]
    public async Task TraitCheck_replay_reports_every_real_violation_and_no_more_false_ones_than_today()
    {
        var matrix = await GateReplay.TraitChecks(TestContext.Current.CancellationToken);

        // Baseline: Edit reports from p=0.6 and warn traits report in Stop mode alongside block ones. Ratchet to p=0.8 and block-only.
        Assert.Equal(1.0, matrix.InterruptRecall);
        Assert.True(matrix.FalseInterruptRate <= 0.25, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"false reports {matrix.FalseInterruptRate} grew past the baseline"));
        Assert.True(matrix.Accuracy >= 0.76 /* 23 of 30 */, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"accuracy {matrix.Accuracy} fell below the baseline"));
    }
}
