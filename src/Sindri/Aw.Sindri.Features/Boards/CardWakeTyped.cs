namespace Aw.Sindri.Features.Boards;

/// <summary>What this process knows about a message it typed.</summary>
/// <param name="Turn">The turn end the agent had reported then. While that mark stands, no turn has begun since.</param>
/// <param name="At">The time right before the first key of the first send.</param>
internal sealed record CardWakeTyped(DateTimeOffset Turn, DateTimeOffset At)
{
    /// <summary>Whether it was seen standing in the input box after Enter.</summary>
    internal bool Stood { get; init; }

    /// <summary>Whether it stood in the box and somebody took it out: it was not sent.</summary>
    internal bool Removed { get; init; }

    /// <summary>Whether it was typed a second time. There is no third.</summary>
    internal bool Twice { get; init; }
}
