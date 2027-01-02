using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The owner's own prompt.</summary>
/// <param name="Prompt">Its id.</param>
/// <param name="At">When.</param>
public sealed record CardOwnerPrompt([property: JsonPropertyName("id")] string Prompt, DateTimeOffset At);
