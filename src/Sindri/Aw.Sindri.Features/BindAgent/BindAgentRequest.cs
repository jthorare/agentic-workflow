using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>
/// agent_bind (boards spec D6; POST /sindri/agents/bind, 'sindri session bind', the agent_bind tool): the calling session ties itself to what it works on. Self-only: the request names no session. Sindri takes the caller's own: the launch
/// of a session Sindri started, else the session whose fleet state file holds <paramref name="RexBlock"/> (the REX_BLOCK of the agent's own environment). At least one of issue, PR and card is given; one left out keeps what the session already had.
/// </summary>
/// <param name="Issue">A tracker issue key ('AW-4916' or 'GH-5430'), or null.</param>
/// <param name="Pr">A PR ('owner/name#42'), or null.</param>
/// <param name="Card">A board card id, or null.</param>
/// <param name="RexBlock">The REX_BLOCK of the caller's own environment; needed for a session Sindri did not launch, null otherwise.</param>
/// <param name="Title">Optional issue title when auto-creating a board card for a non-Linear issue (e.g. a GitHub issue), or null.</param>
internal sealed record BindAgentRequest(string? Issue = null, string? Pr = null, string? Card = null, string? RexBlock = null, string? Title = null) : ICommand<BindAgentResponse>
{
    // why: an agent Sindri started has no REX_BLOCK, so its --rex-block "$REX_BLOCK" is an empty string: not given, for the CLI, the API and MCP alike
    public string? RexBlock { get; init; } = string.IsNullOrEmpty(RexBlock) ? null : RexBlock;
}
