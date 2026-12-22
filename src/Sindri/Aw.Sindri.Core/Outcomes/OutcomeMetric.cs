namespace Aw.Sindri.Core.Outcomes;

/// <summary>
/// One versioned metric definition (issue 5262): which units count, and which of them is the numerator. A change to any field is a new
/// <paramref name="Version"/>, so a result always names the exact rules it was counted with. <see cref="OutcomeCohort.Count"/> reads
/// Name, Version, Horizon, Exclusions, Numerator and MinimumSample; the producer of the observations reads Eligibility, PolicyRevision,
/// Unit and Clock.
/// </summary>
/// <param name="Name">The metric, for example 'pr-correction-rate'.</param>
/// <param name="Version">The version of this definition, from 1.</param>
/// <param name="Cohort">The population it is counted over, for example 'pilot-prs'.</param>
/// <param name="Eligibility">The name of the rule that lets a target into the cohort. The rule itself is the eligibility policy's, not this contract's.</param>
/// <param name="PolicyRevision">The revision of the eligibility policy this definition was frozen with.</param>
/// <param name="Unit">What one unit is, as the prefix of its key: 'github:pr' for a pull request (repository id and number), 'sindri:intake' for an intake.</param>
/// <param name="Clock">Which timestamp an observation's time is, for example 'enrolledAt'. It places a unit in the window and starts its horizon.</param>
/// <param name="Horizon">How long after it enrolled a unit without an outcome stays pending. From then on it is unknown. An outcome confirmed later still counts, up to the cutoff.</param>
/// <param name="Exclusions">The labels that take an enrolled unit out of the cohort, for example 'test' for a test run.</param>
/// <param name="Numerator">Which confirmed outcome the rate counts: <see cref="OutcomeEvidence.Success"/> or <see cref="OutcomeEvidence.Failure"/>.</param>
/// <param name="MinimumSample">The fewest confirmed units a rate needs. Below it the result has counts and no rate.</param>
public sealed record OutcomeMetric(
    string Name,
    int Version,
    string Cohort,
    string Eligibility,
    int PolicyRevision,
    string Unit,
    string Clock,
    TimeSpan Horizon,
    IReadOnlyList<string> Exclusions,
    OutcomeEvidence Numerator,
    int MinimumSample);
