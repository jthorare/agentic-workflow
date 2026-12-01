using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.DiffWorkflow;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/workflows/{slug}/diff?from=N&amp;to=M (#2977): what changes from saved revision N to saved revision M, the route behind 'sindri wf diff' and the workflow_diff tool.
/// A slug or revision of the wrong shape is invalid input, not a 404; a revision the workflow lacks is SND-GRAPH-008.
/// </summary>
internal static class WorkflowDiffEndpoint
{
    internal static RouteGroupBuilder MapWorkflowDiff(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workflows/{slug}/diff", static async (string slug, string? from, string? to, IService<DiffWorkflowRequest, DiffWorkflowResponse> service, CancellationToken ct) =>
        {
            var bound = Bind(slug, from, to);
            return bound.IsError ? ((Result<DiffWorkflowResponse>)bound.Error).ToHttpResult() : (await service.Handle(bound.Value, ct).ConfigureAwait(false)).ToHttpResult();
        });
        return group;
    }

    /// <summary>Binds a diff read: the slug, and the two revisions the query names.</summary>
    /// <param name="slug">The route value.</param>
    /// <param name="from">The ?from= value: the revision before.</param>
    /// <param name="to">The ?to= value: the revision after.</param>
    /// <returns>The request, or SND-CLI-003 invalid input.</returns>
    internal static Result<DiffWorkflowRequest> Bind(string slug, string? from, string? to)
    {
        var parsed = WorkflowReadEndpoints.Slug(slug);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        if (from is null || to is null)
        {
            return SindriErrors.InvalidInput.With("send both saved revisions to compare as ?from=<n>&to=<m> (whole numbers 1 or more)");
        }

        var before = Revision(from);
        var after = before.IsError ? before : Revision(to);
        return after.IsError ? after.Error : new DiffWorkflowRequest(parsed.Value, before.Value, after.Value);
    }

    private static Result<int> Revision(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1
            ? number
            : SindriErrors.InvalidInput.With($"'{text}' is not a revision (a whole number 1 or more)");
}
