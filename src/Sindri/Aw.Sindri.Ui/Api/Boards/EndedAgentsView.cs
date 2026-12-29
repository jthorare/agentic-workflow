namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/agents/ended-together: agents whose terminals went away at the same moment (issue 7063).</summary>
/// <param name="Ended">How many ended; 0 when there is nothing to say.</param>
/// <param name="At">When; it names the group in the POST.</param>
/// <param name="TerminalsClosed">True when their terminals were closed; false when Sindri only lost them.</param>
/// <param name="Cards">The cards whose agents the button brings back.</param>
internal sealed record EndedAgentsView(int Ended = 0, DateTimeOffset? At = null, bool TerminalsClosed = false, IReadOnlyList<string>? Cards = null)
{
    /// <summary>How many were asked to come back and are not back yet.</summary>
    public int Coming { get; init; }

    /// <summary>How many were asked and are back.</summary>
    public int Back { get; init; }

    /// <summary>What to say of each agent that was asked and did not come back, in Sindri's words.</summary>
    public IReadOnlyList<string>? Failed { get; init; }

    /// <summary>Why the others are not brought back, each with its number, in Sindri's words.</summary>
    public IReadOnlyList<string>? Staying { get; init; }
}
