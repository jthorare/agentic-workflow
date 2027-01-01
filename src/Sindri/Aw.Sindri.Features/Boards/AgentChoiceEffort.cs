namespace Aw.Sindri.Features.Boards;

/// <summary>The efforts a model takes (issue 5696).</summary>
/// <param name="Values">The values a person can pick.</param>
/// <param name="Default">The value the model takes when nobody picks one, or null when the model reports no default.</param>
internal sealed record AgentChoiceEffort(IReadOnlyList<string> Values, string? Default);
