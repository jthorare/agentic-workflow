using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>What Sindri remembers of the Mate across its own restarts (issue 5966), one per home.</summary>
/// <param name="Wanted">True from a start until the Mate's agent is seen ended: only a wanted Mate is brought back after a control plane restart.</param>
/// <param name="Agent">The agent the Mate was last started on; null when no start was ever recorded (a Mate older than this record).</param>
/// <param name="Conversation">That agent's own id of the Mate's conversation, or null while Sindri does not know it.</param>
/// <param name="Note">What the owner should know about the last start, such as that it began a new conversation because the last one could not be resumed; else null.</param>
public sealed record MateRecord(bool Wanted, AgentId? Agent = null, SessionId? Conversation = null, string? Note = null);
