namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/agents/ended-together: agents whose terminals went away at the same moment (issue 7063).</summary>
/// <param name="Ended">How many ended; 0 when there is nothing to bring back.</param>
/// <param name="At">When; it names the group in the POST.</param>
/// <param name="TerminalsClosed">True when their terminals were closed; false when Sindri only lost them.</param>
/// <param name="Cards">The cards whose agents were at work.</param>
internal sealed record EndedAgentsView(int Ended = 0, DateTimeOffset? At = null, bool TerminalsClosed = false, IReadOnlyList<string>? Cards = null);
