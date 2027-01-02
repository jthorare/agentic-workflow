using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Reaches the agent that belongs to a card (POST /sindri/agents/wake, 'sindri board card wake'; docs/teams/linux/seams.md section 1).</summary>
/// <param name="Request">A lower-case UUID; the same request again gives the first answer again and sends nothing.</param>
/// <param name="Source">'owner', 'phone', 'pr-event', 'mate' or 'workflow'. It decides the fence and the wording and grants nothing.</param>
/// <param name="Text">What the agent is told, 1 to 4,000 characters.</param>
/// <param name="Card">The card's id; exactly one of this and <paramref name="Pull"/>.</param>
/// <param name="Pull">'owner/name#N'.</param>
/// <param name="EventKey">Required for 'pr-event': one wake per card and key.</param>
/// <param name="ExpectSeat">The seat generation the caller saw.</param>
/// <param name="Provider">Another agent for the seat (from L24).</param>
/// <param name="Model">Another model (from L24).</param>
/// <param name="Effort">Another effort (from L24).</param>
/// <param name="When">'turnEnd' (when left out), 'now' or 'interrupt'.</param>
/// <param name="Attachments">Files kept with POST /sindri/attachments (from L46).</param>
/// <param name="Repo">For a card that never had an agent and names no repo (nor does its board): the repo of its first agent.</param>
public sealed record WakeCardAgentRequest(
    [property: JsonPropertyName("requestId")] string Request,
    string Source,
    string? Text = null,
    string? Card = null,
    string? Pull = null,
    string? EventKey = null,
    long? ExpectSeat = null,
    string? Provider = null,
    string? Model = null,
    string? Effort = null,
    string? When = null,
    IReadOnlyList<string>? Attachments = null,
    string? Repo = null)
{
    /// <inheritdoc />
    public override string ToString() => "WakeCardAgentRequest(hidden)";
}
