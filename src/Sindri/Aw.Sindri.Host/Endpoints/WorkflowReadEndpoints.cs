using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowBlocks;
using Aw.Sindri.Features.ListWorkflowRuns;
using Aw.Sindri.Features.ListWorkflowTemplates;
using Aw.Sindri.Features.ListWorkflows;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Features.SearchWorkflowDocs;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The workflow reads (#2258, PR 8a), the routes behind 'sindri wf list|show|runs|run-show' and the workflow_list, workflow_get, workflow_runs and workflow_run_get tools:
/// GET /sindri/workflows, /sindri/workflows/{slug}, /sindri/workflows/{slug}/runs (filtered by ?status, ?since, ?until and paged by ?before, #4334) and /sindri/workflow-runs/{run}; and GET /sindri/workflows/trigger-events, the trigger step's recent events (#3201). A slug or run id of the wrong shape is invalid input, not a 404.
/// </summary>
internal static class WorkflowReadEndpoints
{
    internal static RouteGroupBuilder MapWorkflowReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workflows", static async (bool? includeArchived, IService<ListWorkflowsRequest, ListWorkflowsResponse> service, CancellationToken ct)
            => (await service.Handle(new ListWorkflowsRequest { IncludeArchived = includeArchived == true }, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Workflows.WorkflowList>();
        // why: the literal routes below win over '/workflows/{slug}', so 'blocks', 'docs' and 'trigger-events' can't be slugs
        _ = group.MapGet("/workflows/trigger-events", static async (HttpRequest http, IService<ListTriggerEventsRequest, ListTriggerEventsResponse> service, CancellationToken ct) =>
        {
            var request = TriggerEvents(http.Query);
            return request.IsError ? ((Result<ListTriggerEventsResponse>)request.Error).ToHttpResult() : (await service.Handle(request.Value, ct).ConfigureAwait(false)).ToHttpResult();
        });
        _ = group.MapGet("/workflows/blocks", static async (IService<ListWorkflowBlocksRequest, ListWorkflowBlocksResponse> service, CancellationToken ct)
            => (await service.Handle(new ListWorkflowBlocksRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Workflows.WorkflowBlockList>();
        _ = group.MapGet("/workflows/templates", static async (IService<ListWorkflowTemplatesRequest, ListWorkflowTemplatesResponse> service, CancellationToken ct)
            => (await service.Handle(new ListWorkflowTemplatesRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Workflows.WorkflowTemplateList>();
        _ = group.MapGet("/workflows/docs", static async (string? question, string? page, IService<SearchWorkflowDocsRequest, SearchWorkflowDocsResponse> service, CancellationToken ct)
            => (await service.Handle(new SearchWorkflowDocsRequest(question, page), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Workflows.Http.SearchWorkflowDocsResponse>();
        _ = group.MapGet("/workflows/{slug}", static async (string slug, string? revision, IService<GetWorkflowRequest, GetWorkflowResponse> service, CancellationToken ct) =>
        {
            var parsed = Show(slug, revision);
            return parsed.IsError ? ((Result<GetWorkflowResponse>)parsed.Error).ToHttpResult() : (await service.Handle(parsed.Value, ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Workflows.WorkflowView>();
        return group.MapRunReads();
    }

    // The run list and one run: a session reads both with their free text fenced.
    private static RouteGroupBuilder MapRunReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workflows/{slug}/runs", static async (string slug, HttpRequest http, IService<ListWorkflowRunsRequest, ListWorkflowRunsResponse> service, ICallerContextAccessor callers, IRunFencing fencing, CancellationToken ct) =>
        {
            var request = RunsPage(slug, http.Query);   // offset and limit (#3305), and the filter (#4334; #4466: a repeated ?status= adds to the list, like a comma list)
            if (request.IsError)
            {
                return ((Result<ListWorkflowRunsResponse>)request.Error).ToHttpResult();
            }

            var answer = await service.Handle(request.Value, ct).ConfigureAwait(false);
            return answer.IsError || callers.Current?.Class != CallerClass.Session ? answer.ToHttpResult() : fencing.Runs(answer.Value);
        })
            .WithContract<Contracts.Workflows.WorkflowRunList>();
        _ = group.MapGet("/workflow-runs/{run}", static async (string run, IService<GetWorkflowRunRequest, GetWorkflowRunResponse> service, ICallerContextAccessor callers, IRunFencing fencing, CancellationToken ct) =>
        {
            var parsed = Run(run);
            if (parsed.IsError)
            {
                return ((Result<GetWorkflowRunResponse>)parsed.Error).ToHttpResult();
            }

            var answer = await service.Handle(new GetWorkflowRunRequest(parsed.Value), ct).ConfigureAwait(false);
            return answer.IsError || callers.Current?.Class != CallerClass.Session ? answer.ToHttpResult() : fencing.Run(answer.Value);
        })
            .WithContract<Contracts.Workflows.WorkflowRunView>();
        return group;
    }

    // why: four optional query values; the limit is the one that must be a number, so a value that is not a whole number 1 or more is refused here, not turned into the default
    private static Result<ListTriggerEventsRequest> TriggerEvents(IQueryCollection query)
    {
        int? limit = null;
        if (Text(query, "limit") is { } text)
        {
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
            {
                return SindriErrors.InvalidInput.With($"'{text}' is not a limit (a whole number 1 or more)");
            }

            limit = parsed;
        }

        return new ListTriggerEventsRequest(Text(query, "kind"), Text(query, "connection"), Text(query, "filter"), limit);
    }

    // The app pages past the newest runs with ?before=, the run id a page starts after (#4557), as 'sindri wf runs --before' does; only the MCP tool workflow_runs still sends ?offset=; a value that is not a whole number is refused here, not read as the first page
    private static Result<ListWorkflowRunsRequest> RunsPage(string slug, IQueryCollection query)
    {
        var parsed = Slug(slug);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        var offset = Whole(query, "offset", least: 0, fallback: 0);
        if (offset.IsError)
        {
            return offset.Error;
        }

        var limit = Whole(query, "limit", least: 1, ListWorkflowRunsService.Newest);
        if (limit.IsError)
        {
            return limit.Error;
        }

        var statuses = query["status"];
        var filter = RunsFilter.Parse(statuses.Count > 0 ? string.Join(',', statuses.ToArray()) : null, query["since"].FirstOrDefault(), query["until"].FirstOrDefault(), query["before"].FirstOrDefault());
        return filter.IsError ? filter.Error : new ListWorkflowRunsRequest(parsed.Value, offset.Value, limit.Value) { Filter = filter.Value };
    }

    // A whole number query value of at least 'least', or the fallback when the call names none.
    private static Result<int> Whole(IQueryCollection query, string name, int least, int fallback)
    {
        if (Text(query, name) is not { } text)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed >= least
            ? parsed
            : SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"'{text}' is not a {name} (a whole number {least} or more)"));
    }

    private static string? Text(IQueryCollection query, string name) => query.TryGetValue(name, out var values) && values.Count > 0 ? values[0] : null;

    /// <summary>Binds a workflow read: the slug and the optional ?revision=N|latest.</summary>
    /// <param name="slug">The route value.</param>
    /// <param name="revision">The query value, or null.</param>
    /// <returns>The request, or SND-API invalid input.</returns>
    internal static Result<GetWorkflowRequest> Show(string slug, string? revision)
    {
        var parsed = Slug(slug);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        if (revision is null)
        {
            return new GetWorkflowRequest(parsed.Value);
        }

        if (string.Equals(revision, "latest", StringComparison.Ordinal))
        {
            return new GetWorkflowRequest(parsed.Value, Revision: null, Newest: true);
        }

        return int.TryParse(revision, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1
            ? new GetWorkflowRequest(parsed.Value, number)
            : SindriErrors.InvalidInput.With($"'{revision}' is not a revision ('latest' or a whole number 1 or more)");
    }

    /// <summary>Binds a workflow slug from a route value.</summary>
    /// <param name="slug">The route value.</param>
    /// <returns>The slug, or SND-API invalid input.</returns>
    internal static Result<WorkflowSlug> Slug(string slug) =>
        WorkflowSlug.TryFrom(slug, out var parsed) ? parsed : SindriErrors.InvalidInput.With($"'{slug}' is not a workflow slug (lowercase letters, digits and '-')");

    /// <summary>Binds a run id from a route value.</summary>
    /// <param name="run">The route value.</param>
    /// <returns>The run id, or SND-API invalid input.</returns>
    internal static Result<WorkflowRunId> Run(string run) =>
        WorkflowRunId.TryFrom(run, out var parsed) ? parsed : SindriErrors.InvalidInput.With($"'{run}' is not a run id ('<slug>@<revision>:<occurrence>')");
}
