using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>An open question.</summary>
/// <param name="Question">The question's id, for a reply.</param>
/// <param name="Choices">The offered answers.</param>
public sealed record CardSeatQuestion([property: JsonPropertyName("id")] string Question, IReadOnlyList<string> Choices);
