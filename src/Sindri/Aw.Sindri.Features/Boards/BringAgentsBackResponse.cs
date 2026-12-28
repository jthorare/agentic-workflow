using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the button did.</summary>
/// <param name="Cards">The cards whose agents were asked to come back, a few at a time; empty when nobody was left to ask.</param>
public sealed record BringAgentsBackResponse(IReadOnlyList<BoardCardId> Cards);
