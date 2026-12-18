using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Triggers;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Starts the active revision of a triage workflow (default 'bug-to-pr') directly over Core graph ports so slices stay isolated (AW1003).</summary>
internal sealed class LinearTriageWorkflowStarter(IWorkflowStore workflows, IWorkflowRunStore runs, IGraphRunStarter starter, TimeProvider clock)
{
    internal async ValueTask<Result<(string? RunId, string Status)>> StartActive(string slugText, string payloadJson, string actor, CancellationToken cancellationToken)
    {
        if (!WorkflowSlug.TryFrom(slugText, out var slug))
        {
            return SindriErrors.InvalidInput.With($"'{slugText}' is not a workflow slug (lowercase letters, digits and '-')");
        }

        var payload = ManualTrigger.Payload(payloadJson);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return listed.Value.FirstOrDefault(r => r.Slug == slug) is not { ActiveRevision: { } active } record
            ? (null, "not_configured")
            : await StartRevision(record, active, payload.Value, actor, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(string? RunId, string Status)>> StartRevision(
        WorkflowRecord record,
        int active,
        System.Text.Json.Nodes.JsonObject? payload,
        string actor,
        CancellationToken cancellationToken)
    {
        var revision = await workflows.GetRevision(record.Id, active, cancellationToken).ConfigureAwait(false);
        var next = await WorkflowRunNumbers.Next(runs, record.Id, cancellationToken).ConfigureAwait(false);
        if (revision.IsError || next.IsError)
        {
            return revision.IsError ? revision.Error : next.Error;
        }

        var triggerJson = ManualTrigger.Build(revision.Value, payload, actor, clock.GetUtcNow()).ToJsonString();
        var started = await starter.Start(
            new GraphStartRequest(record.Id, record.Slug, revision.Value.Revision, next.Value, triggerJson, Concurrency(revision.Value.Spec.Concurrency)),
            cancellationToken).ConfigureAwait(false);
        return started.IsError ? started.Error : (started.Value.RunId.Value, StatusOf(started.Value.Kind));
    }

    private static string StatusOf(GraphStartKind kind) => kind switch
    {
        GraphStartKind.Skipped => "skipped",
        GraphStartKind.Queued => "queued",
        GraphStartKind.Started => "started",
        _ => "started",
    };

    private static GraphConcurrency Concurrency(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };
}
