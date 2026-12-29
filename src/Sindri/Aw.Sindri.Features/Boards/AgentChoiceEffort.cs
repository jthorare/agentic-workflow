namespace Aw.Sindri.Features.Boards;

/// <summary>The efforts a model takes (issue 5696). No model has one yet: the field holds its place in the answer.</summary>
/// <param name="Values">The values a person can pick.</param>
/// <param name="Default">The value the model takes when nobody picks one.</param>
internal sealed record AgentChoiceEffort(IReadOnlyList<string> Values, string Default);
