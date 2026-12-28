using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>One of the agents that ended together.</summary>
/// <param name="Launch">The launch that ended.</param>
/// <param name="Card">Its card, or null.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Why">Why it did not come back, as sentences; null unless it was asked and did not.</param>
internal sealed record EndedAgent(LaunchRow Launch, BoardCardRow? Card, EndedAgentState State, string? Why = null);
