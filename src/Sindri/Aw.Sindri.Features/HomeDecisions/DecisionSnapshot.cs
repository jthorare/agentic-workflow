using Aw.Sindri.Core.HomeReads;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>A decision read for an act: what a person sees of it, and what the answer is sent with.</summary>
/// <param name="Ask">The ask as GET /sindri/home/rows/{id} serves it.</param>
/// <param name="Question">The workflow question behind it, or null when its source is another one.</param>
/// <param name="Closed">Why it takes no act any more, or null while it is open.</param>
internal sealed record DecisionSnapshot(HomeAsk Ask, AskedQuestion? Question, string? Closed);
