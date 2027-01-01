using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// The one place on a card where an agent may work, as read (issue 6030; docs/teams/linux/seams.md section 2). GET /sindri/boards/cards/{card}/agent answers it,
/// and GET /sindri/board-cards/{card} holds it in 'agent'.
/// </summary>
/// <param name="Generation">0 when the card never had an agent; grows with each new session.</param>
/// <param name="Occupant">'step', 'mate' or 'none'.</param>
/// <param name="State">'none', 'starting', 'working', 'asking', 'idle', 'reconnecting', 'continuing', 'paused' or 'ended'.</param>
/// <param name="Route">Where typed text goes now: 'reply', 'wake' or 'none'.</param>
/// <param name="Resumable">Whether the old conversation can go on.</param>
/// <param name="Queued">How many messages wait.</param>
/// <param name="Waiting">The messages that wait, oldest first.</param>
/// <param name="Refusal">Why nothing takes text, when <paramref name="Route"/> is 'none'.</param>
/// <param name="Provider">'claude-code', 'codex', 'cursor', 'antigravity' or null.</param>
/// <param name="Model">The model; null when nobody sits there or it is not known.</param>
/// <param name="Effort">How hard the model thinks; null when nobody sits there or the model has no such choice.</param>
/// <param name="Launch">The launch in the seat.</param>
/// <param name="Run">The run, for a step.</param>
/// <param name="Node">The node, for a step.</param>
/// <param name="Terminal">The path of the live terminal route.</param>
/// <param name="LastTerminal">The last output of an ended session.</param>
/// <param name="Question">The open question.</param>
/// <param name="OwnerPrompt">The owner's last own prompt in this session.</param>
/// <param name="Recovery">The object of seam 4.</param>
public sealed record CardAgentSeat(
    long Generation,
    string Occupant,
    string State,
    string Route,
    bool Resumable,
    int Queued,
    IReadOnlyList<CardWaitingMessage> Waiting,
    CardSeatRefusal? Refusal = null,
    string? Provider = null,
    string? Model = null,
    string? Effort = null,
    string? Launch = null,
    string? Run = null,
    string? Node = null,
    string? Terminal = null,
    string? LastTerminal = null,
    CardSeatQuestion? Question = null,
    CardOwnerPrompt? OwnerPrompt = null,
    JsonElement? Recovery = null)
{
    /// <summary>The terminal session of <see cref="Launch"/>, as the terminal route takes it ('&lt;provider&gt;/snd-&lt;launch&gt;'), or null without a launch.</summary>
    public string? Session { get; init; }

    /// <summary>Why the card's last start or resume failed, where nothing runs and a wake still works; null otherwise. A press is not refused.</summary>
    public CardSeatRefusal? LastFailure { get; init; }

    /// <summary>Since when an 'idle' agent's own background work runs: it goes on by itself, so the card is not free. Null when none runs.</summary>
    public DateTimeOffset? BackgroundSince { get; init; }

    /// <summary>The agents a person can choose for the next Start, where it opens a new conversation; null everywhere else.</summary>
    public IReadOnlyList<CardSeatChoice>? Choices { get; init; }

    /// <summary>The agent of the card's lost conversation, which a new one keeps while nobody chose another; not part of the answer.</summary>
    [JsonIgnore]
    public string? Kept { get; init; }
}
