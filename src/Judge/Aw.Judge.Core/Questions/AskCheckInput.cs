namespace Aw.Judge.Core.Questions;

/// <summary>ask-check's input (hook contract: done-gate.sh sends the agent's last turn, the saved brief and the working tree's changed lines).</summary>
/// <param name="TranscriptTail">The tail of the transcript.</param>
/// <param name="Brief">The session's saved dispatch brief as text, when there is one.</param>
/// <param name="DiffLines">Lines added and removed in the working tree (git diff --numstat HEAD), when the hook could count them.</param>
public sealed record AskCheckInput(string TranscriptTail, string? Brief = null, int? DiffLines = null);
