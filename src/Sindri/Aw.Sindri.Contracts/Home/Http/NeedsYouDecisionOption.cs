using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One option of a <c>NeedsYouDecision</c> (issue #2789).</summary>
/// <param name="Id">The option.</param>
/// <param name="Label">The label.</param>
/// <param name="Cli">The command line that picks it.</param>
/// <param name="RejectLike">True when the option declines or rejects.</param>
public sealed record NeedsYouDecisionOption(DecisionOption Id, string Label, string Cli, bool RejectLike);
