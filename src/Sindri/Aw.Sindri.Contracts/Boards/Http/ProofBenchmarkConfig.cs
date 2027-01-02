namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>How a board's command is measured on the base and on the head of a pull request.</summary>
/// <param name="WarmupRuns">Runs of each side before the first one that counts.</param>
/// <param name="Samples">Runs of each side that count.</param>
/// <param name="NoiseFloorPercent">A change up to this size is noise.</param>
/// <param name="MaxRegressionPercent">How much worse than the noise a value may get.</param>
/// <param name="MaxNoiseIqrPercent">The widest spread of one side's samples.</param>
/// <param name="ExclusiveHoldSeconds">How long the measured runs may keep other heavy jobs waiting.</param>
/// <param name="HeavySlotWaitSeconds">How long to wait until the heavy jobs that run now are done.</param>
public sealed record ProofBenchmarkConfig(
    int WarmupRuns = 1, int Samples = 5, double NoiseFloorPercent = 5.0, double MaxRegressionPercent = 0.0, double MaxNoiseIqrPercent = 15.0,
    int ExclusiveHoldSeconds = 300, int HeavySlotWaitSeconds = 120);
