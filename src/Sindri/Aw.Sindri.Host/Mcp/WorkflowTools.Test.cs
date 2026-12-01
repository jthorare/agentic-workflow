using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.TestWorkflow;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class WorkflowTools
{
    private static async ValueTask<CallToolResult> CallTest(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = BindTest(services, arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var answer = await services.GetRequiredService<IService<TestWorkflowRequest, TestWorkflowResponse>>().Handle(request.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static started => string.Create(CultureInfo.InvariantCulture, $"started test run {started.Run.Value} of revision {started.Revision}; read it with workflow_run_get"));
    }

    private static Result<TestWorkflowRequest> BindTest(IServiceProvider services, IDictionary<string, JsonElement>? arguments)
    {
        var slug = McpArguments.Only(Test, arguments, ["slug", "revision", "trigger", "withModel", "withAgents"]) is { } refused ? refused : Slug(Test, arguments);
        if (slug.IsError)
        {
            return slug.Error;
        }

        var trigger = Json(Test, arguments, "trigger", JsonValueKind.Object);
        if (trigger.IsError)
        {
            return trigger.Error;
        }

        var revision = McpArguments.OptionalLong(Test, arguments, "revision", min: 1, max: int.MaxValue);
        if (revision.IsError)
        {
            return revision.Error;
        }

        var flags = TestFlags(arguments);
        return flags.IsError
            ? flags.Error
            : new TestWorkflowRequest(slug.Value, (int?)revision.Value, trigger.Value, TriggerEvent: null, Pins: null, flags.Value.Model, flags.Value.Agents, By(services));
    }

    private static Result<(bool Model, bool Agents)> TestFlags(IDictionary<string, JsonElement>? arguments)
    {
        var model = McpArguments.OptionalBool(Test, arguments, "withModel");
        var agents = McpArguments.OptionalBool(Test, arguments, "withAgents");
        return model.IsError ? model.Error : agents.IsError ? agents.Error : (model.Value == true, agents.Value == true);
    }
}
