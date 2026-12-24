namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'triage_answer' node gives the port.</summary>
/// <param name="Key">The triage row's key (the needs-you row id of the question).</param>
/// <param name="Text">A free-text answer, or null.</param>
/// <param name="Choice">One of the question's choices, or null.</param>
public sealed record TriageAnswerAsk(string Key, string? Text, string? Choice);
