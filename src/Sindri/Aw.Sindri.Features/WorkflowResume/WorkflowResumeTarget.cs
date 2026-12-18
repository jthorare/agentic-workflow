using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>Grouped binding target checked by <see cref="WorkflowResumeGuards"/> for both live requests and crash-recovery intents.</summary>
internal sealed record WorkflowResumeTarget(
    WorkflowRunId Run,
    NodeId Node,
    int? Item,
    long ExpectedQuestionSequence,
    string? Text,
    string? Choice,
    int? ExpectedAttempt,
    BoardCardId? Card,
    long? ExpectedCardVersion,
    string? ExpectedBranch,
    WorktreeId? Worktree)
{
    public static WorkflowResumeTarget From(ResumeWorkflowRequest request) =>
        new(request.Run, request.Node, request.Item, request.ExpectedQuestionSequence, request.Text, request.Choice,
            request.ExpectedAttempt, request.Card, request.ExpectedCardVersion, request.ExpectedBranch, request.Worktree);

    public static WorkflowResumeTarget From(WorkflowResumeIntentPayload intent) =>
        new(intent.Run, intent.Node, intent.Item, intent.QuestionSequence, intent.Text, intent.Choice,
            intent.ExpectedAttempt, intent.Card, intent.ExpectedCardVersion, intent.ExpectedBranch, intent.Worktree);
}
