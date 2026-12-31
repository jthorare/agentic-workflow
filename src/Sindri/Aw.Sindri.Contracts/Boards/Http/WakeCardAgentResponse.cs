using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What became of a wake.</summary>
/// <param name="Request">The request id.</param>
/// <param name="Card">The card, as sent or found.</param>
/// <param name="Outcome">'delivered', 'queued', 'resumed', 'started', 'answered', 'uncertain' or 'cancelled'.</param>
/// <param name="Generation">The seat's number after this call.</param>
/// <param name="Occupant">'step' or 'mate'.</param>
/// <param name="Launch">The launch.</param>
/// <param name="Run">The run, for a step.</param>
/// <param name="Node">The node, for a step.</param>
/// <param name="Conversation">'same' or 'new'.</param>
/// <param name="Note">Why the conversation is new, or why the text waits.</param>
/// <param name="Warning">A start that went on with low memory or a nearly full disk (from L31).</param>
public sealed record WakeCardAgentResponse(
    [property: JsonPropertyName("requestId")] string Request,
    BoardCardId Card,
    string Outcome,
    long Generation,
    string? Occupant = null,
    string? Launch = null,
    string? Run = null,
    string? Node = null,
    string? Conversation = null,
    string? Note = null,
    string? Warning = null)
{
    public string? Text { get; init; }
    public string? Session { get; init; }
}
