using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>A message that waits.</summary>
/// <param name="Request">The wake's request id, for a take back.</param>
/// <param name="Text">The text, redacted as stored.</param>
/// <param name="Source">Who sent it.</param>
/// <param name="At">When.</param>
public sealed record CardWaitingMessage([property: JsonPropertyName("requestId")] string Request, string Text, string Source, DateTimeOffset At);
