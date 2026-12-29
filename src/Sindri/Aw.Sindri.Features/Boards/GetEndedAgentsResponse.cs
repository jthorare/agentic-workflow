using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Agents that ended together.</summary>
/// <param name="Ended">How many ended; 0 when there is nothing to say.</param>
/// <param name="At">When the first of them ended; it names the group in the POST. Null when there is none.</param>
/// <param name="TerminalsClosed">True when their terminals were closed; false when Sindri only lost them, as after a restart of the computer.</param>
/// <param name="Cards">The cards whose agents the button brings back.</param>
public sealed record GetEndedAgentsResponse(
    int Ended,
    DateTimeOffset? At,
    bool TerminalsClosed,
    IReadOnlyList<BoardCardId> Cards)
{
    /// <summary>How many were asked to come back and are not back yet.</summary>
    public int Coming { get; init; }

    /// <summary>How many were asked and got their message.</summary>
    public int Back { get; init; }

    /// <summary>What to say of each agent that was asked and did not come back: its card, and why.</summary>
    public IReadOnlyList<string> Failed { get; init; } = [];

    /// <summary>Why the others are not brought back, each with its number, such as "1 was on a finished card".</summary>
    public IReadOnlyList<string> Staying { get; init; } = [];
}
