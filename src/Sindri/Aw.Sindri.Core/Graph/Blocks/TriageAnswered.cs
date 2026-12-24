using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'triage_answer' node did.</summary>
/// <param name="Outcome">Answered or held.</param>
/// <param name="Risk">The risk the question was classified with.</param>
/// <param name="Answer">The answer given, or null when the question was held.</param>
public sealed record TriageAnswered(TriageOutcome Outcome, TriageRisk Risk, string? Answer);
