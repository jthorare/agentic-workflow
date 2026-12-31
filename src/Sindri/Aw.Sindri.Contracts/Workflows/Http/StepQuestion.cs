using Aw.Sindri.Contracts.Projects.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The unanswered question a waiting step asks.</summary>
/// <param name="Question">The question.</param>
/// <param name="Choices">The answers it takes; empty when it takes any text.</param>
/// <param name="Observed">What was seen that led to it, or null.</param>
/// <param name="Recommended">The choice the asker recommends, or null.</param>
/// <param name="Ask">The version an answer names.</param>
/// <param name="FreeText">True when a question with choices also takes a typed answer.</param>
public sealed record StepQuestion(string Question, IReadOnlyList<string> Choices, string? Observed, string? Recommended, long Ask, bool FreeText);
