using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Resumes a waiting 'ask_owner' workflow node exactly once after an owner answer (POST /sindri/workflow-runs/{run}/nodes/{node}/resume, issue 5252).
/// Persists the answer and resume intent atomically in the ledger, binds strictly to expected question version, actor, attempt, card version and branch,
/// and reconciles cleanly after a crash between recording and delivery.
/// </summary>
/// <param name="Run">The original waiting run.</param>
/// <param name="Node">The waiting 'ask_owner' node.</param>
/// <param name="Text">A free-text answer, or null when picking a choice.</param>
/// <param name="Choice">One of the question's choices, or null when sending free text.</param>
/// <param name="ExpectedQuestionSequence">The ledger sequence of the 'workflow.question' the owner saw.</param>
/// <param name="Item">The 1-based item inside a 'for_each' loop, or null.</param>
/// <param name="ExpectedAttempt">The expected run occurrence/attempt, or null when unbound.</param>
/// <param name="ExpectedActor">Optional explicit owner actor binding checked alongside <see cref="OwnerCaller"/>.</param>
/// <param name="Card">The bound board card, or null (auto-resolved from the run's linked item when available).</param>
/// <param name="ExpectedCardVersion">The expected board card version, or null when unbound.</param>
/// <param name="ExpectedBranch">The expected worktree branch, or null when unbound.</param>
/// <param name="Worktree">The tracked worktree checked for <paramref name="ExpectedBranch"/>, or null (auto-resolved from <paramref name="Card"/>).</param>
internal sealed record ResumeWorkflowRequest(
    WorkflowRunId Run,
    NodeId Node,
    string? Text,
    string? Choice,
    long ExpectedQuestionSequence,
    int? Item = null,
    int? ExpectedAttempt = null,
    string? ExpectedActor = null,
    BoardCardId? Card = null,
    long? ExpectedCardVersion = null,
    string? ExpectedBranch = null,
    WorktreeId? Worktree = null) : ICommand<ResumeWorkflowResponse>;
