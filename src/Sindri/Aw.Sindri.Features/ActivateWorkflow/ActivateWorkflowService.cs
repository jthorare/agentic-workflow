using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Resources;

namespace Aw.Sindri.Features.ActivateWorkflow;

/// <summary>
/// Activates a revision after it passes the activation checks (findings are SND-GRAPH findings and nothing changes). An unknown slug or revision is SND-GRAPH-008, an archived workflow SND-GRAPH-011.
/// The revision's declared resources are provisioned first (agent-first PR 14): a failure (SND-RES-001 and the rest) refuses the activate and the workflow stays as it was.
/// </summary>
/// <param name="workflows">The workflows.</param>
/// <param name="checker">Builds the validator.</param>
/// <param name="log">Writes the lifecycle event.</param>
/// <param name="callers">The current caller.</param>
/// <param name="provisioner">Makes the revision's declared resources exist (agent-first PR 14); null on a build with no resources.</param>
/// <param name="boardBindings">Refreshes non-disabled board bindings pinned to this workflow; null when boards are not wired.</param>
internal sealed class ActivateWorkflowService(IWorkflowStore workflows, IWorkflowChecker checker, WorkflowChangeLog log, ICallerContextAccessor callers, IResourceProvisioner? provisioner = null, IBoardBindingSync? boardBindings = null) : IService<ActivateWorkflowRequest, ActivateWorkflowResponse>
{
    public async ValueTask<Result<ActivateWorkflowResponse>> Handle(ActivateWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.Class is not (CallerClass.Human or CallerClass.Session or CallerClass.Service))
        {
            return SindriErrors.AuthRefused.With("Workflow activation requires a recognized caller");
        }

        var found = await FindActive(request.Slug, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var record = found.Value;
        var revision = await workflows.GetRevision(record.Id, request.Revision ?? record.LatestRevision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        if (RunSkillStartGuard.ActivationRefusal(revision.Value.Spec, callers.Current?.Class) is { } refusedActivation)
        {
            return SindriErrors.AuthRefused.With(refusedActivation);
        }

        if (OwnerOnlySteps.Refusal(callers, revision.Value.Spec, "turning on") is { } notOwner)
        {
            return notOwner;
        }

        if (await FindingsOf(record.Slug, revision.Value.Spec, cancellationToken).ConfigureAwait(false) is { } findings)
        {
            return findings;
        }

        return await ActivateAndRecord(record, revision.Value, request.By, cancellationToken).ConfigureAwait(false);
    }

    // null when the revision may be activated
    private async ValueTask<Error?> FindingsOf(WorkflowSlug slug, GraphSpec spec, CancellationToken cancellationToken)
    {
        var validator = await checker.Validator(cancellationToken).ConfigureAwait(false);
        var result = validator.Validate(spec, GraphMode.Activate);
        var loops = await CallLoops.Find(slug, spec, workflows, cancellationToken).ConfigureAwait(false);
        if (loops.IsError)
        {
            return loops.Error;
        }

        return !result.Passed || loops.Value.Count > 0
            ? SindriErrors.GraphFindings.With(string.Join("; ", result.Blocking.Concat(loops.Value).Select(static f => f.ToString())))
            : null;
    }

    private async ValueTask<Result<WorkflowRecord>> FindActive(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: true, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var record = listed.Value.FirstOrDefault(r => r.Slug == slug);
        if (record is null)
        {
            return SindriErrors.GraphNotFound.With($"no workflow '{slug.Value}'; list the workflows to see what exists");
        }

        return record.ArchivedAt is not null
            ? SindriErrors.GraphArchived.With($"'{slug.Value}' is archived; create a new workflow from its spec under another slug (an archived slug stays reserved) to run it again")
            : record;
    }

    private async ValueTask<Result<ActivateWorkflowResponse>> ActivateAndRecord(WorkflowRecord record, WorkflowRevision revision, string by, CancellationToken cancellationToken)
    {
        if (log.LeaseProblem() is { } down)
        {
            return down;
        }

        if (await Provision(record.Slug, revision.Spec, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var activated = await workflows.Activate(record.Id, revision.Revision, cancellationToken).ConfigureAwait(false);
        if (activated.IsError)
        {
            return activated.Error;
        }

        var recorded = await log.Record(EventTypes.WorkflowActivated, new WorkflowChangedPayload(record.Id, record.Slug, revision.Revision, revision.SpecHash, by), cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        if (boardBindings is not null)
        {
            var refreshed = await boardBindings.RefreshForWorkflow(record.Slug, revision.Revision, GraphJson.Hash(revision.Spec), cancellationToken).ConfigureAwait(false);
            if (refreshed.IsError)
            {
                return refreshed.Error;
            }
        }

        return new ActivateWorkflowResponse(record.Slug, revision.Revision, revision.SpecHash);
    }

    // why: the same files a run gets (GraphResourceEnsurer before each node), made here so a bad declaration or a full disk shows at activate, not at the first run
    private async ValueTask<Error?> Provision(WorkflowSlug slug, GraphSpec spec, CancellationToken cancellationToken)
    {
        if (provisioner is null || spec.Resources is null)
        {
            return null;
        }

        var owner = ResourceOwner.Parse($"workflow:{slug.Value}");
        if (owner.IsError)
        {
            return owner.Error;
        }

        var ensured = await provisioner.Ensure(owner.Value, GraphResourceSpec.From(spec.Resources), cancellationToken).ConfigureAwait(false);
        return ensured.IsError ? ensured.Error : null;
    }
}
