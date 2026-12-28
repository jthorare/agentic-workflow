namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/workflow-runs/{run}/nodes/{node}/resume (issue 5252).</summary>
/// <param name="Text">A free-text answer, or null when picking a choice.</param>
/// <param name="Choice">One of the question's choices, or null when sending free text.</param>
/// <param name="QuestionSequence">The ledger sequence of the open 'workflow.question' the owner saw.</param>
/// <param name="Item">The 1-based item inside a 'for_each' loop, or null.</param>
/// <param name="ExpectedAttempt">The expected run occurrence/attempt, or null when unbound.</param>
/// <param name="ExpectedActor">Optional explicit actor binding checked alongside owner auth.</param>
/// <param name="Card">The bound board card id, or null.</param>
/// <param name="ExpectedCardVersion">The expected board card version, or null.</param>
/// <param name="ExpectedBranch">The expected git branch for the card's worktree, or null.</param>
/// <param name="Worktree">The tracked worktree id checked for <paramref name="ExpectedBranch"/>, or null.</param>
/// <param name="Note">Refused when not blank: this route keeps no note.</param>
internal sealed record ResumeWorkflowBody(
    string? Text = null,
    string? Choice = null,
    long QuestionSequence = 0,
    int? Item = null,
    int? ExpectedAttempt = null,
    string? ExpectedActor = null,
    string? Card = null,
    long? ExpectedCardVersion = null,
    string? ExpectedBranch = null,
    string? Worktree = null,
    string? Note = null);
