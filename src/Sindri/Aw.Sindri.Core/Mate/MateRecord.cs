using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>What Sindri remembers of the Mate across its own restarts (issue 5966), one per home.</summary>
/// <param name="Wanted">True from a start until the Mate's agent is seen ended: only a wanted Mate is brought back after a control plane restart.</param>
/// <param name="Agent">The agent the Mate was last started on; null when no start was ever recorded (a Mate older than this record).</param>
/// <param name="Conversation">That agent's own id of the Mate's conversation, or null while Sindri does not know it.</param>
/// <param name="Note">What the owner should know about the last start, such as that it began a new conversation because the last one could not be resumed; else null.</param>
public sealed record MateRecord(bool Wanted, AgentId? Agent = null, SessionId? Conversation = null, string? Note = null)
{
    /// <summary>The loopback port written to this Mate's MCP configuration, or null for older records.</summary>
    public int? ForwarderPort { get; init; }

    /// <summary>The launch whose credentials the forwarder used at start. The secret stays in memory.</summary>
    public LaunchId? Launch { get; init; }

    /// <summary>The block returned by Rex at launch, or null for tmux and older records.</summary>
    public string? RexBlock { get; init; }

    /// <summary>Whether the listener still serves this launch, even if a later listener reused the port.</summary>
    public bool Matches(IMateForwarder forwarder, MateRexBlock? rex) =>
        ForwarderPort is { } port && port == forwarder.Port && Launch is { } launch && launch == forwarder.Launch
        && (rex is null || string.Equals(RexBlock, rex.Block, StringComparison.Ordinal));

    /// <summary>The conversations with the agents that were the Mate before, by agent id (issue 5696); null when there is none. The one with <see cref="Agent"/> is never in it.</summary>
    public IReadOnlyDictionary<string, SessionId>? Others { get; init; }

    /// <summary>The model the Mate was started on; null for the agent's own default.</summary>
    public string? Model { get; init; }

    /// <summary>The effort the Mate was started with; null for the default.</summary>
    public string? Effort { get; init; }

    /// <summary>True when a person picked the agent.</summary>
    public bool Picked { get; init; }

    /// <summary>The agents that ran out of usage or could not start, by agent id, and until when Sindri leaves them out; null when there is none.</summary>
    public IReadOnlyDictionary<string, DateTimeOffset>? Out { get; init; }

    /// <summary>The id of the owner's last message that was handed to another agent for an answer, so that it is never handed over twice; else null.</summary>
    public string? Resent { get; init; }

    /// <summary>What the Mate goes on with once its running answer ends; null when no switch waits.</summary>
    public MateChoice? Next { get; init; }

    /// <summary>The Mate's conversation with <paramref name="agent"/>.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>Its id, or null when Sindri knows none.</returns>
    public SessionId? ConversationWith(AgentId agent) =>
        Agent is not { } now || now == agent ? Conversation : Others is not null && Others.TryGetValue(agent.Value, out var other) ? other : null;
}
