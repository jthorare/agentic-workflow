using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Profile;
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
/// <param name="profiles">Reads the owner’s current session activation grant.</param>
internal sealed class ActivateWorkflowService(IWorkflowStore workflows, IWorkflowChecker checker, WorkflowChangeLog log, ICallerContextAccessor callers, IResourceProvisioner? provisioner = null, IProfileSource? profiles = null) : IService<ActivateWorkflowRequest, ActivateWorkflowResponse>
{
    public async ValueTask<Result<ActivateWorkflowResponse>> Handle(ActivateWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = callers.Current?.Class;
        var grant = caller == CallerClass.Session ? await Grant(request, cancellationToken).ConfigureAwait(false) : null;
        if (caller is not (CallerClass.Human or CallerClass.Service) && grant is null)
        {
            return Refused();
        }

        return await Activate(request, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ActivateWorkflowResponse>> Activate(ActivateWorkflowRequest request, string? grant, CancellationToken cancellationToken)
    {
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

        if (grant is not null && (record.WasActivated || record.LatestRevision != revision.Value.Revision || !string.Equals(grant, revision.Value.SpecHash, StringComparison.Ordinal)))
        {
            return Refused();
        }

        var validator = await checker.Validator(cancellationToken).ConfigureAwait(false);
        var result = validator.Validate(revision.Value.Spec, GraphMode.Activate);
        if (!result.Passed)
        {
            return SindriErrors.GraphFindings.With(string.Join("; ", result.Blocking.Select(static f => f.ToString())));
        }

        return await ActivateAndRecord(record, revision.Value, request.By, grant is not null, cancellationToken).ConfigureAwait(false);
    }

    private static Error Refused() => SindriErrors.AuthRefused.With("Ask the owner to activate this workflow or grant its first activation in workflow.sessionActivation and name the revision");

    private async ValueTask<string?> Grant(ActivateWorkflowRequest request, CancellationToken cancellationToken)
    {
        if (profiles is null || request.Revision is not int revision || request.UntestedOk)
        {
            return null;
        }

        var live = await profiles.Load(cancellationToken).ConfigureAwait(false);
        var permission = live.IsSuccess ? live.Value.Profile.Workflow?.SessionActivation : null;
        var prefix = string.Create(CultureInfo.InvariantCulture, $"{request.Slug.Value}@{revision}:");
        return permission is not null && permission.StartsWith(prefix, StringComparison.Ordinal) ? permission[prefix.Length..] : null;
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

    private async ValueTask<Result<ActivateWorkflowResponse>> ActivateAndRecord(WorkflowRecord record, WorkflowRevision revision, string by, bool firstOnly, CancellationToken cancellationToken)
    {
        if (log.LeaseProblem() is { } down)
        {
            return down;
        }

        if (await Provision(record.Slug, revision.Spec, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var activated = firstOnly
            ? await workflows.ActivateFirst(record.Id, revision.Revision, cancellationToken).ConfigureAwait(false)
            : await workflows.Activate(record.Id, revision.Revision, cancellationToken).ConfigureAwait(false);
        if (activated.IsError)
        {
            return activated.Error;
        }

        var recorded = await log.Record(EventTypes.WorkflowActivated, new WorkflowChangedPayload(record.Id, record.Slug, revision.Revision, revision.SpecHash, by), cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : new ActivateWorkflowResponse(record.Slug, revision.Revision, revision.SpecHash);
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
