namespace Aw.Sindri.Contracts;

/// <summary>The decision a decision row of GET /sindri/needs-you carries, so the app makes no second read for it.</summary>
/// <param name="Id">The decision id (DEC-…).</param>
/// <param name="Question">What is asked.</param>
/// <param name="FiledBy">Who asked.</param>
/// <param name="Recommended">The id of the recommended option.</param>
/// <param name="Options">The answers on offer, in order.</param>
public sealed record NeedsYouDecisionView(string Id, string Question, string FiledBy, string Recommended, IReadOnlyList<DecisionOptionView> Options);
