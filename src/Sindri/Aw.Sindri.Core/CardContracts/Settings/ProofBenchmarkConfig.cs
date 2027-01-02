namespace Aw.Sindri.Core.CardContracts.Settings;

/// <summary>How a board's command is measured on the base and on the head of a pull request.</summary>
/// <param name="WarmupRuns">Runs of each side before the first one that counts.</param>
/// <param name="Samples">Runs of each side that count. An odd number has an exact median.</param>
/// <param name="NoiseFloorPercent">A change up to this size is noise.</param>
/// <param name="MaxRegressionPercent">How much worse than the noise a value may get.</param>
/// <param name="MaxNoiseIqrPercent">The widest spread of one side's samples, as a share of its median. A wider one says that the computer was too busy to measure.</param>
/// <param name="ExclusiveHoldSeconds">How long the measured runs may keep other heavy jobs waiting.</param>
/// <param name="HeavySlotWaitSeconds">How long to wait until the heavy jobs that run now are done.</param>
public sealed record ProofBenchmarkConfig(
    int WarmupRuns = 1, int Samples = 5, double NoiseFloorPercent = 5.0, double MaxRegressionPercent = 0.0, double MaxNoiseIqrPercent = 15.0,
    int ExclusiveHoldSeconds = 300, int HeavySlotWaitSeconds = 120)
{
    /// <summary>Checks every bound before a setting is recorded.</summary>
    /// <returns>Whether all are in range.</returns>
    public bool IsValid() => WarmupRuns is >= 0 and <= 5 && Samples is >= 3 and <= 21
        && NoiseFloorPercent is >= 0.5 and <= 50.0 && MaxRegressionPercent is >= 0.0 and <= 25.0 && MaxNoiseIqrPercent is >= 1.0 and <= 100.0
        && ExclusiveHoldSeconds is >= 30 and <= 900 && HeavySlotWaitSeconds is >= 10 and <= 600;
}
