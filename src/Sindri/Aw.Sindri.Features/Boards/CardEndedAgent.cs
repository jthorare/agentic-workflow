using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's agent that ended and can be resumed.</summary>
/// <param name="StoppedAt">When a person stopped it; null when it ended in another way.</param>
/// <param name="Refusal">Why a Resume would be refused; null when nothing refuses it.</param>
internal sealed record CardEndedAgent(DateTimeOffset? StoppedAt, CardSeatRefusal? Refusal);
