namespace Aw.Sindri.Core.CardContracts;

/// <summary>What became of a message for the agent that runs for a card.</summary>
/// <param name="Wake">The message, as the card's queue holds it now.</param>
/// <param name="Launch">The launch it went to, or the one it waits for.</param>
/// <param name="Run">That launch's run, for a step.</param>
/// <param name="Node">That launch's node, for a step.</param>
/// <param name="Note">A sentence for the person who sent it, or null.</param>
public sealed record CardAgentTold(CardWake Wake, string? Launch, string? Run, string? Node, string? Note)
{
    /// <summary>True when this call started the session that the message waits for.</summary>
    public bool Resumed { get; init; }

    /// <summary>True when the card's first agent starts for this message, or did.</summary>
    public bool Started { get; init; }

    /// <summary>True when the message is kept and no agent is asked for, until what holds it changes.</summary>
    public bool Held { get; init; }

    /// <summary>The agent provider of <see cref="Launch"/> (e.g. 'claude-code', 'antigravity', 'codex'), or null when unknown.</summary>
    public string? Provider { get; init; }
}
