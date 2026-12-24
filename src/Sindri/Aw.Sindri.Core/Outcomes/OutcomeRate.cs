namespace Aw.Sindri.Core.Outcomes;

/// <summary>A rate kept as its two counts (issue 5262), so '2 of 16' is never shown as a bare percentage. The denominator is never 0: no rate is null.</summary>
/// <param name="Numerator">The units counted.</param>
/// <param name="Denominator">The units they are counted out of, at least 1.</param>
public sealed record OutcomeRate(int Numerator, int Denominator);
