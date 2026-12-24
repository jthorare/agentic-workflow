namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>The versions the person saw, as 'ask.expect' gave them. Each defaults to null, so a body that leaves one out is refused with SND-HOME-011 and not by the binder.</summary>
/// <param name="Ask">The question's version.</param>
/// <param name="Evidence">The digest of what they read.</param>
/// <param name="Card">The board card and its version, or null when the decision had no card.</param>
internal sealed record DecisionExpect(string? Ask = null, string? Evidence = null, string? Card = null);
