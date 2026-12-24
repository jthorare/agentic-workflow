using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Outcomes;

/// <summary>One fact about one unit (issue 5262): it binds a definition to an eligible target and to the ledger event the fact came from.</summary>
/// <param name="Metric">The definition's name.</param>
/// <param name="MetricVersion">The definition's version.</param>
/// <param name="Unit">The target, for example 'github:pr/1296269-42'. Every attempt and outcome of one target carries the same key.</param>
/// <param name="Evidence">What the event says about the unit.</param>
/// <param name="Sequence">The ledger sequence of the source event. A cutoff is a bound on this number.</param>
/// <param name="At">The source event's time on the definition's clock.</param>
/// <param name="Attempt">For an attempt, its number within the unit. A delivery repeated with the same number is the same attempt.</param>
/// <param name="Session">The agent session that did the work, when one is known. A session is counted once per cohort.</param>
/// <param name="Labels">For an enrollment, the labels the definition's exclusions are matched against.</param>
public sealed record OutcomeObservation(
    string Metric,
    int MetricVersion,
    RecordKey Unit,
    OutcomeEvidence Evidence,
    long Sequence,
    DateTimeOffset At,
    int Attempt = 0,
    SessionId? Session = null,
    IReadOnlyList<string>? Labels = null);
