using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.TestWorkflow;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class WorkflowTools
{
    private static Tool TestTool { get; } = new()
    {
        Name = Test,
        Description = "Start a test run of a workflow's newest saved revision (revision names another) after it passes the activation checks. The workflow may be off. Nothing real is sent or written: notifications, items, writes and agents are recorded as 'would have' rows. "
            + "It answers the run at once (mode 'test'); read it with workflow_run_get. A session may not turn on withModel or withAgents (they spend the owner's usage; SND-AUTH-002). Picking a real event and pinning outputs are not built yet.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["slug"] = ContextTools.Property("string", SlugText),
            ["revision"] = ContextTools.Property("integer", "A saved revision to test; the newest when left out", minimum: 1),
            ["trigger"] = ContextTools.Property("object", "The trigger payload the test hands the workflow, a JSON object; empty when left out"),
            ["withModel"] = ContextTools.Property("boolean", "True to let 'prompt' steps call the model for real (owner only)"),
            ["withAgents"] = ContextTools.Property("boolean", "True to let 'run_agent' steps start a real agent in the sandbox (owner only)"),
        }, required: ["slug"]),
        Annotations = Write(),
    };

    private static async ValueTask<CallToolResult> CallTest(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = BindTest(services, arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var answer = await services.GetRequiredService<IService<TestWorkflowRequest, TestWorkflowResponse>>().Handle(request.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static started => $"started test run {started.Run.Value} of revision {started.Revision}; read it with workflow_run_get");
    }

    private static Result<TestWorkflowRequest> BindTest(IServiceProvider services, IDictionary<string, JsonElement>? arguments)
    {
        var slug = McpArguments.Only(Test, arguments, ["slug", "revision", "trigger", "withModel", "withAgents"]) is { } refused ? refused : Slug(Test, arguments);
        var trigger = Json(Test, arguments, "trigger", JsonValueKind.Object);
        var revision = McpArguments.OptionalLong(Test, arguments, "revision", min: 1, max: int.MaxValue);
        var model = McpArguments.OptionalBool(Test, arguments, "withModel");
        var agents = McpArguments.OptionalBool(Test, arguments, "withAgents");
        if (slug.IsError || trigger.IsError || revision.IsError || model.IsError || agents.IsError)
        {
            return slug.IsError ? slug.Error : trigger.IsError ? trigger.Error : revision.IsError ? revision.Error : model.IsError ? model.Error : agents.Error;
        }

        return new TestWorkflowRequest(slug.Value, (int?)revision.Value, trigger.Value, TriggerEvent: null, Pins: null, model.Value == true, agents.Value == true, By(services));
    }
}
