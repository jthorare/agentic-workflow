namespace Aw.Judge.Tests.Replay;

/// <summary>One replayed case: the calibrated decision, what the gate decided and how.</summary>
/// <param name="Id">The case id.</param>
/// <param name="Expected">The calibrated decision.</param>
/// <param name="Actual">The gate's decision.</param>
/// <param name="ByPreRule">True when a pre-rule settled it before any model.</param>
/// <param name="PreRuleMs">How long the pre-rule took; null when the gate has none.</param>
internal sealed record ReplayRow(string Id, string Expected, string Actual, bool ByPreRule, double? PreRuleMs);
