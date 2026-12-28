using Aw.Kernel;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

// open questions a card's run is waiting on
internal sealed partial class CardReplyTargets
{
    private async ValueTask<Result<IReadOnlyList<CardReplyTarget>>> Questions(WorkflowRunRow run, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var found = new List<CardReplyTarget>();
        // why: the workflow leaves an 'ask_owner' node 'running' while it waits, so the posted question says whether a node asks, not its status (issue 5813)
        foreach (var node in nodes.Value.Where(static n => n.Status is NodeRunStatus.Running or NodeRunStatus.Waiting))
        {
            var answer = new GraphAnswer(run.Id, node.NodeId, Text: null, Choice: null, By: string.Empty) { Item = node.ItemIndex > 0 ? node.ItemIndex : null };
            var asked = await new QuestionAsks(views, ledger, events).Open(answer, cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value is not { } open)
            {
                continue;
            }

            found.Add(Asked(answer, open.Sequence, open.Payload));
        }

        return Results.Success<IReadOnlyList<CardReplyTarget>>(found);
    }

    private static CardReplyTarget Asked(GraphAnswer answer, long sequence, WorkflowQuestionPayload payload)
    {
        var canonical = QuestionAsks.Key("ask", answer);
        return new CardReplyTarget(QuestionRoute, canonical, Token(QuestionRoute, canonical, sequence), string.Empty)
        {
            Answer = answer,
            QuestionSequence = sequence,
            Question = payload.Question,
            Choices = payload.Choices,
            FreeText = payload.FreeText,
            Observed = payload.Observed,
            Recommended = payload.Recommended,
            AskedInTerminal = payload.Launch is not null,
        };
    }
}
