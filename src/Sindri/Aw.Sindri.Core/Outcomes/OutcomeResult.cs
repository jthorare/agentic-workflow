using System.Globalization;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Outcomes;

/// <summary>One count of one definition at one cutoff (issue 5262). The same definition, bounds and events always give the same result.</summary>
/// <param name="Contract">The version of this payload's shape: <see cref="OutcomeCohort.Contract"/>. A reader refuses any other.</param>
/// <param name="Metric">The definition's name.</param>
/// <param name="MetricVersion">The definition's version.</param>
/// <param name="Cohort">The definition's cohort.</param>
/// <param name="PolicyRevision">The eligibility policy revision the definition was frozen with.</param>
/// <param name="Bounds">The window and the cutoff sequence.</param>
/// <param name="Counts">The units.</param>
/// <param name="Rate">The numerator over the confirmed units; null when the result is incomplete, no unit is confirmed, or fewer are than the minimum sample.</param>
/// <param name="Coverage">The confirmed units over the eligible ones; null when the result is incomplete or no unit is eligible.</param>
/// <param name="Missing">Why events up to the cutoff were not all read; empty for a complete result.</param>
public sealed record OutcomeResult(
    int Contract,
    string Metric,
    int MetricVersion,
    string Cohort,
    int PolicyRevision,
    OutcomeBounds Bounds,
    OutcomeCounts Counts,
    OutcomeRate? Rate,
    OutcomeRate? Coverage,
    IReadOnlyList<OutcomeMissing> Missing)
{
    /// <summary>Whether every event up to the cutoff was read. An incomplete result carries counts of what was read and no rate.</summary>
    [JsonIgnore]
    public bool Complete => Missing.Count == 0;

    /// <summary>What makes two results the same result: cohort, definition and version, policy revision, window and cutoff. A count at a later cutoff has another key.</summary>
    [JsonIgnore]
    public string Key => string.Create(
        CultureInfo.InvariantCulture,
        $"{Cohort}/{Metric}@{MetricVersion}/p{PolicyRevision}/{Bounds.From.UtcDateTime:yyyyMMddTHHmmssZ}..{Bounds.To.UtcDateTime:yyyyMMddTHHmmssZ}:{Bounds.Cutoff}");
}
