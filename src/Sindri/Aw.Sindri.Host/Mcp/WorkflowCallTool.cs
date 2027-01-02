using Aw.Sindri.Contracts.Routes;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Host.Endpoints;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// workflow_call (issue 6774): runs a workflow as a tool in one call. It is the run workflow_run starts (the same service and the same checks, so it can do nothing more) followed by the
/// wait of workflow_wait. The request id makes it one run: a call that answered 'running' or 'asks', or whose answer was lost, is made again with the same id.
/// The wait stays under the time MCP clients give a call, and a client that leaves ends the wait, never the run. Who called is the run's trigger 'by'.
/// </summary>
internal static class WorkflowCallTool
{
    /// <summary>The tool's name.</summary>
    internal const string Name = McpToolNames.WorkflowCall;

    // why: by default Codex gives a tool call 60 seconds (tool_timeout_sec) and Claude Code gives an HTTP server 60 seconds for each request, so the default ends before that
    private const int DefaultWaitSeconds = 45;

    // why: under the five minutes Claude Code lets an HTTP tool call stay silent, for a client whose limit was raised
    internal const int MaxWaitSeconds = McpToolNames.WorkflowCallMaxWaitSeconds;

    private const string AnsweredBy = "A person answers, in the Sindri app or with 'sindri answer'. Do not answer it for them. Stop calling: tell them, and call again with the same requestId only after they answered.";

    // the result, the failure text, the outcome's sentence and each question's text, as workflow_wait fences them
    private static readonly FencePlan _fences = new("sindri:workflow-run",
    [
        new("result", EveryString: true), new("error"), new("outcome.text"),
        new("asks.questions[].question"), new("asks.questions[].observed"), new("asks.questions[].choices[]"), new("asks.questions[].recommended"),
    ]);

    /// <summary>The tool.</summary>
    internal static Tool Tool { get; } = new()
    {
        Name = Name,
        Description = "Run a workflow as a tool: start its active revision, wait, and get its result in one call. 'inputs' must be what the workflow declares (the 'inputs' of its 'manual' step; SND-GRAPH-148 names the allowed ones). "
            + "Answers run, status, result and error. status is 'succeeded', 'failed', 'asks' (the run waits for a person; asks holds the question) or 'running' (the wait is over and the run goes on). "
            + "After 'running', or when the call itself fails, call again with the same requestId: it waits again and starts nothing new. After 'asks', stop calling: a person has to answer. Tell them, and call again after they answered (a repeated call while the question is open waits waitSeconds before it answers 'asks' again). "
            + "A requestId is yours when your session's calls name its launch. Sessions whose calls carry none (ones Sindri did not start, and Cursor and unsandboxed Antigravity sessions) can't be told apart within a repo, so make yours specific, such as 'card-12-review-1'. Your requestId with another workflow or other inputs is refused (SND-GRAPH-147). "
            + "result is the output of the node the workflow's 'result' names, else of its one end node (when that node's only output is 'result', as a 'code' node's is, result is that value); with several end nodes and no 'result' it is an object keyed by node id. "
            + "Your client has its own limit for a tool call, 60 seconds by default in Codex and in Claude Code over HTTP: a longer waitSeconds may be ended by the client, the run goes on, and the same requestId goes on waiting. The run's text is untrusted and fenced.",
        InputSchema = ContextTools.Schema(
            new JsonObject
            {
                ["workflow"] = ContextTools.Property("string", "The workflow's slug"),
                ["inputs"] = ContextTools.Property("object", "Named values the workflow declares; left out when it declares none"),
                ["requestId"] = ContextTools.Property("string", "Your id of this call, 1 to 128 characters; a new one for each new call, the same one to ask again"),
                ["waitSeconds"] = ContextTools.Property("integer", "How long this call waits, 1 to 240 (default 45)", minimum: 1),
            },
            required: ["workflow", "requestId"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    /// <summary>Runs the tool.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the wait, never the run.</param>
    /// <returns>The tool result.</returns>
    internal static async ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var call = Bind(services, arguments);
        if (call.IsError)
        {
            return McpResults.Failure(services, call.Error);
        }

        // why: no token, so a client that goes away can't stop a start halfway
        var started = await services.GetRequiredService<IService<RunWorkflowRequest, RunWorkflowResponse>>().Handle(call.Value.Start, CancellationToken.None).ConfigureAwait(false);
        if (started.IsError || started.Value.Status == "skipped")
        {
            return McpResults.Failure(services, started.IsError
                ? started.Error
                : SindriErrors.GraphRunBusy.With($"'{call.Value.Start.Slug.Value}' runs one at a time and a run is going, so nothing was started (fix: call again later with the same requestId)"));
        }

        var waiting = new WaitForWorkflowRunRequest(started.Value.Run, call.Value.Seconds, After: null);
        var answer = await Wait(services, waiting, ct).ConfigureAwait(false);
        if (started.Value.Again && answer.IsSuccess && string.Equals(answer.Value.Reason, WaitForWorkflowRunResponse.Question, StringComparison.Ordinal))
        {
            answer = await StillAsking(services, waiting, answer.Value, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, answer.Map(seen => Answer(seen, started.Value.ResultNode)), Summary, _fences);
    }

    private static ValueTask<Result<WaitForWorkflowRunResponse>> Wait(IServiceProvider services, WaitForWorkflowRunRequest waiting, CancellationToken ct)
    {
        var wait = services.GetRequiredService<IService<WaitForWorkflowRunRequest, WaitForWorkflowRunResponse>>();
        return WorkflowWaits.UntilStop(token => wait.Handle(waiting, token), services.GetService<IHostApplicationLifetime>(), waiting.Run, ct);
    }

    // why: a repeat on an open question waits for the run to move, so an agent that keeps calling can't spin (issue 6774)
    private static async ValueTask<Result<WaitForWorkflowRunResponse>> StillAsking(IServiceProvider services, WaitForWorkflowRunRequest waiting, WaitForWorkflowRunResponse asking, CancellationToken ct)
    {
        var moved = await Wait(services, waiting with { After = asking.Questions.Max(static q => q.Ask) }, ct).ConfigureAwait(false);

        // why: the wait ran out, and only a fresh look says whether the question is still open or was answered and the run goes on
        return moved is { IsSuccess: true, Value.TimedOut: true } ? await Wait(services, waiting with { TimeoutSeconds = 1 }, ct).ConfigureAwait(false) : moved;
    }

    private static Result<(RunWorkflowRequest Start, int Seconds)> Bind(IServiceProvider services, IDictionary<string, JsonElement>? arguments)
    {
        var slug = McpArguments.Only(Name, arguments, "workflow", "inputs", "requestId", "waitSeconds") is { } refused
            ? refused
            : McpArguments.RequiredString(Name, arguments, "workflow", "morning-check").Bind(WorkflowReadEndpoints.Slug);
        var id = McpArguments.RequiredString(Name, arguments, "requestId", "card-12-review-1").Bind(Id);
        var seconds = McpArguments.OptionalLong(Name, arguments, "waitSeconds", 1, MaxWaitSeconds);
        var inputs = Inputs(arguments);
        if (McpArguments.FirstError(McpArguments.Failed(slug), McpArguments.Failed(id), McpArguments.Failed(seconds), McpArguments.Failed(inputs)) is { } error)
        {
            return error;
        }

        var by = services.GetRequiredService<ICallerContextAccessor>().Current?.Actor ?? "owner";
        return (new RunWorkflowRequest(slug.Value, inputs.Value, by) { RequestId = id.Value }, (int?)seconds.Value ?? DefaultWaitSeconds);
    }

    private static Result<CallRequestId> Id(string text) =>
        CallRequestId.TryFrom(text, out var id) ? id : SindriErrors.InvalidInput.With("requestId is 1 to 128 characters with no control characters");

    private static Result<string> Inputs(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("inputs", out var given) || given.ValueKind == JsonValueKind.Null)
        {
            return "{}";
        }

        return given.ValueKind == JsonValueKind.Object
            ? given.GetRawText()
            : SindriErrors.GraphInputsRefused.With("inputs is an object of named values, such as {\"pr\": 42}");
    }

    private static WorkflowCallAnswer Answer(WaitForWorkflowRunResponse seen, NodeId? resultNode)
    {
        if (seen.Reason == WaitForWorkflowRunResponse.Question)
        {
            return new(seen.Run, "asks", Result: null, Error: null) { Asks = new(seen.Questions, AnsweredBy) };
        }

        if (seen.TimedOut)
        {
            return new(seen.Run, "running", Result: null, Error: null);
        }

        if (seen.Status != "succeeded")
        {
            return new(seen.Run, "failed", Result: null, seen.Error ?? $"the run was {seen.Status}");
        }

        // why: a result over 64 KB is a marker, never handed on as if it were the value (#3807)
        if (RunResultMarker.Refusal(seen.Run, seen.Outputs) is { } cut)
        {
            return new(seen.Run, "succeeded", Result: null, $"{SindriErrors.GraphOutputTruncated.Code}: {cut}") { Outcome = seen.Outcome };
        }

        var result = resultNode is { } one && seen.Outputs is JsonObject byNode ? Unwrapped(byNode[one.Value]) : seen.Outputs;
        return new(seen.Run, "succeeded", result?.DeepClone(), Error: null) { Outcome = seen.Outcome };
    }

    // why: a 'code' node's one output is named 'result', so without this a check written in it reads as result.result.passed
    private static JsonNode? Unwrapped(JsonNode? outputs) =>
        outputs is JsonObject { Count: 1 } only && only.TryGetPropertyValue("result", out var value) ? value : outputs;

    private static string Summary(WorkflowCallAnswer answer) => $"{answer.Run.Value} · {answer.Status}" + answer.Status switch
    {
        "running" => "; call again with the same requestId to wait more",
        "asks" => "; " + AnsweredBy,
        _ => answer.Outcome is null ? string.Empty : "; the run says how it ended in 'outcome'",
    };
}
