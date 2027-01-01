using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads the owner's yes to a merge from the ledger, where the answer names who gave it. A step's own output is never taken for it.</summary>
/// <param name="ledger">The answers.</param>
/// <param name="events">Reads the events.</param>
/// <param name="clock">Times the wait.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowMergeApproval(ILedgerReader ledger, EventFactory events, TimeProvider clock)
{
    private const int Tries = 40;

    private static readonly TimeSpan _between = TimeSpan.FromMilliseconds(250);

    /// <summary>Who said yes.</summary>
    /// <param name="merge">The merge, with the step that asked.</param>
    /// <param name="node">That step.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The owner's actor, or SND-AUTH-002.</returns>
    internal async ValueTask<Result<string>> By(BoardCardToMerge merge, NodeId node, CancellationToken cancellationToken)
    {
        var key = QuestionAsks.Key(EventTypes.WorkflowAnswered, merge.Run, node);
        for (var attempt = 1; ; attempt++)
        {
            var read = await ledger.ByKey(key, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            if (read.Value is { } recorded)
            {
                var answer = events.Payload<WorkflowAnsweredPayload>(recorded);
                return answer.IsError ? answer.Error : Yes(answer.Value, node, merge.ApproveChoice);
            }

            if (attempt == Tries)
            {
                return SindriErrors.AuthRefused.With($"no answer of '{node.Value}' is on record in this run");
            }

            // why a wait: the workflow takes the answer first and the ledger records it a moment later
            await Task.Delay(_between, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    private static Result<string> Yes(WorkflowAnsweredPayload answer, NodeId node, string choice) =>
        !string.Equals(answer.Answer, choice, StringComparison.Ordinal) ? SindriErrors.AuthRefused.With($"'{node.Value}' was not answered with '{choice}'")
        : !OwnerApproval.IsOwner(answer.By) ? SindriErrors.AuthRefused.With($"'{node.Value}' was answered by '{answer.By}', not by you")
        : answer.By;
}
