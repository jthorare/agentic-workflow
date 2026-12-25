using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>A message that waits.</summary>
/// <param name="Request">The wake's request id, for a take back.</param>
/// <param name="Text">The text, redacted as stored.</param>
/// <param name="Source">Who sent it.</param>
/// <param name="At">When.</param>
public sealed record CardWaitingMessage([property: JsonPropertyName("requestId")] string Request, string Text, string Source, DateTimeOffset At)
{
    /// <summary>Why it still waits when the card's agent takes messages, or null: it was written for an agent that no longer runs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    /// <summary>Sindri has stopped trying to send it. It stays, and holds back what comes after it, until a person takes it back.</summary>
    public bool GivenUp { get; init; }
}
