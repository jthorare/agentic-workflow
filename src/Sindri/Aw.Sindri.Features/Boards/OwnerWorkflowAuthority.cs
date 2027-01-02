using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether a run is of a workflow revision the owner turned on. A merge, and a link that vouches for a commit, rest on that: an agent session can write and start workflows, but not one of these.</summary>
/// <param name="runs">The runs.</param>
/// <param name="workflows">The workflows.</param>
/// <param name="ledger">Who turned a revision on.</param>
/// <param name="events">Reads the events.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class OwnerWorkflowAuthority(IWorkflowRunStore runs, IWorkflowStore workflows, ILedgerReader ledger, EventFactory events)
{
    /// <summary>Checks a run.</summary>
    /// <param name="run">The run, or null when no run asks.</param>
    /// <param name="what">What the run wants to do, for the refusal.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Nothing, or SND-AUTH-002 with the reason.</returns>
    internal async ValueTask<Result<Unit>> Allowed(WorkflowRunId? run, string what, CancellationToken cancellationToken)
    {
        if (run is not { } id)
        {
            return Refused(what, "no workflow run asks for it");
        }

        var found = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var record = await workflows.Get(found.Value.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (record.IsError)
        {
            return record.Error;
        }

        if (!string.Equals(found.Value.Mode, WorkflowRunMode.Live, StringComparison.Ordinal))
        {
            return Refused(what, "this is a test run");
        }

        var (revision, slug) = (found.Value.Revision, record.Value.Slug.Value);
        if (record.Value.ArchivedAt is not null || record.Value.ActiveRevision != revision)
        {
            return Refused(what, string.Create(CultureInfo.InvariantCulture, $"revision {revision} of '{slug}' is not the active one"));
        }

        return await TurnedOn(found.Value, slug, what, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a step of the run's workflow is a question the workflow asks.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The step.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Nothing, or SND-AUTH-002: an agent's own question could say one thing and have its answer merge another.</returns>
    internal async ValueTask<Result<Unit>> Asks(WorkflowRunId run, NodeId node, CancellationToken cancellationToken)
    {
        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var revision = await workflows.GetRevision(found.Value.WorkflowId, found.Value.Revision, cancellationToken).ConfigureAwait(false);
        return revision.IsError ? revision.Error
            : revision.Value.Spec.Nodes.Any(n => n.Id == node && string.Equals(n.Type, AskOwnerBlock.TypeName, StringComparison.Ordinal)) ? Unit.Value
            : SindriErrors.AuthRefused.With($"'{node.Value}' is no ask_owner step of this workflow, so its answer approves nothing");
    }

    private async ValueTask<Result<Unit>> TurnedOn(WorkflowRun run, string slug, string what, CancellationToken cancellationToken)
    {
        var newest = await WorkflowActivationScan.Newest(ledger, events, run.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (newest.IsError)
        {
            return newest.Error;
        }

        return newest.Value is { } activated && activated.Revision == run.Revision && OwnerApproval.IsOwner(activated.By)
            ? Unit.Value
            : Refused(what, string.Create(CultureInfo.InvariantCulture,
                $"you did not turn on revision {run.Revision} of '{slug}' yourself (fix: sindri wf activate {slug})"));
    }

    private static Error Refused(string what, string why) => SindriErrors.AuthRefused.With($"{what}: {why}");

    /// <summary>Whether a workflow the owner turned on linked its review of this commit to the card.</summary>
    /// <param name="detail">The card with its history.</param>
    /// <param name="head">The commit.</param>
    /// <returns>True when it did.</returns>
    // why the actor in the history: a link's view doesn't say who made it, and only a workflow the owner turned on can write this link as the workflow service (OwnerWorkflowAuthority)
    internal static bool Reviewed(BoardCardDetail detail, string head)
    {
        var reviewed = BoardCardTarget.Of(BoardCardLinkKind.Evidence, $"{OwnerOnlySteps.ReviewedPrefix}{head}@");
        return reviewed is not null && detail.History.Any(line => line.Change == BoardCardChange.Linked
            && string.Equals(line.Actor, WorkflowBoardCardMover.Actor, StringComparison.Ordinal)
            && line.Target?.StartsWith(reviewed, StringComparison.OrdinalIgnoreCase) == true);
    }
}
