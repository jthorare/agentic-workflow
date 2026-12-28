using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.WorkflowResume;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/workflow-runs/{run}/nodes/{node}/resume (issue 5252): exact-once resume of a waiting 'ask_owner' node, by a person or an agent session.</summary>
internal static class ResumeWorkflowEndpoint
{
    internal static RouteGroupBuilder MapResumeWorkflow(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/workflow-runs/{run}/nodes/{node}/resume", static async (
            string run,
            string node,
            ResumeWorkflowBody? body,
            IService<ResumeWorkflowRequest, ResumeWorkflowResponse> service,
            CancellationToken ct) =>
        {
            var request = string.IsNullOrWhiteSpace(body?.Note)
                ? ParseRequest(run, node, body)
                : SindriErrors.InvalidInput.With("resume takes no 'note'; nothing was sent (fix: POST .../answer with the note)");
            return request.IsError
                ? ((Result<ResumeWorkflowResponse>)request.Error).ToHttpResult()
                : (await service.Handle(request.Value, ct).ConfigureAwait(false)).ToHttpResult();
        });
        return group;
    }

    private static Result<ResumeWorkflowRequest> ParseRequest(string run, string node, ResumeWorkflowBody? body)
    {
        if (!WorkflowRunId.TryFrom(run, out var parsedRun))
        {
            return SindriErrors.InvalidInput.With($"'{run}' is not a run id ('<slug>@<revision>:<occurrence>')");
        }

        if (!NodeId.TryFrom(node, out var parsedNode))
        {
            return SindriErrors.InvalidInput.With($"'{node}' is not a node id (a lowercase letter, then lowercase letters, digits and '_')");
        }

        var input = body ?? new ResumeWorkflowBody();
        var card = ParseOptionalCard(input.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        var worktree = ParseOptionalWorktree(input.Worktree);
        if (worktree.IsError)
        {
            return worktree.Error;
        }

        return new ResumeWorkflowRequest(
            parsedRun,
            parsedNode,
            input.Text,
            input.Choice,
            input.QuestionSequence,
            input.Item,
            input.ExpectedAttempt,
            input.ExpectedActor,
            card.Value,
            input.ExpectedCardVersion,
            input.ExpectedBranch,
            worktree.Value);
    }

    private static Result<BoardCardId?> ParseOptionalCard(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (BoardCardId?)null;
        }

        return BoardCardId.TryFrom(raw, out var parsed)
            ? (BoardCardId?)parsed
            : SindriErrors.InvalidInput.With($"'{raw}' is not a board card id");
    }

    private static Result<WorktreeId?> ParseOptionalWorktree(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (WorktreeId?)null;
        }

        return WorktreeId.TryFrom(raw, out var parsed)
            ? (WorktreeId?)parsed
            : SindriErrors.InvalidInput.With($"'{raw}' is not a worktree id ('wt_' and 12 lower-case hex digits)");
    }
}
