namespace Aw.Sindri.Features.Boards;

/// <summary>When a message was typed.</summary>
/// <param name="Turn">The turn end the agent had reported then. While that mark stands, no turn has begun since.</param>
/// <param name="At">The time right before the first key.</param>
internal sealed record CardWakeTyped(DateTimeOffset Turn, DateTimeOffset At);
