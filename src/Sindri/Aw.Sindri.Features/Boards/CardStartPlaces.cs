using Aw.Kernel.Registration;
using Aw.Sindri.Features.Boards.WipQueue;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a start needs free: the card's own seat, which a workflow step may hold, a slot of the limit on agents at a time, and a turn when many come back together.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record CardStartPlaces(CardSeatHolder? Seat = null, AgentWipLimiter? Slots = null, TogetherPace? Pace = null);
