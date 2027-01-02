using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/decisions/{decisionId}: '{choice, note?}'; the decision comes from the route.</summary>
/// <param name="Choice">One of the decision's options.</param>
/// <param name="Note">A note, or null.</param>
public sealed record DecideBody(DecisionOption Choice, string? Note = null);
