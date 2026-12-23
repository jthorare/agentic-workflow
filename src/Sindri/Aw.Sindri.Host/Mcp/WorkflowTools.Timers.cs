using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.ApplyWorkflowOps;
using Aw.Sindri.Features.ArmWorkflowTimer;
using Aw.Sindri.Features.CancelWorkflowRun;
using Aw.Sindri.Features.CreateWorkflow;
using Aw.Sindri.Features.DeleteWorkflow;
using Aw.Sindri.Features.ListWorkflowBlocks;
using Aw.Sindri.Features.PauseWorkflow;
using Aw.Sindri.Features.ReplaceWorkflow;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Features.SearchWorkflowDocs;
using Aw.Sindri.Features.ValidateWorkflow;
using Aw.Sindri.Host.Endpoints;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class WorkflowTools
{
    private static async ValueTask<CallToolResult> CallScheduleOnce(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var run = McpArguments.Only(ScheduleOnce, arguments, ["run", "note", "key", "delay", "at", "node", "item"]) is { } refused
            ? refused
            : McpArguments.RequiredString(ScheduleOnce, arguments, "run", "morning-check@3:12").Bind(WorkflowReadEndpoints.Run);
        var note = McpArguments.RequiredString(ScheduleOnce, arguments, "note", "check CI");
        var key = McpArguments.RequiredString(ScheduleOnce, arguments, "key", "check-ci-1");
        var delay = McpArguments.OptionalString(ScheduleOnce, arguments, "delay");
        var at = McpArguments.OptionalString(ScheduleOnce, arguments, "at");
        var node = McpArguments.OptionalString(ScheduleOnce, arguments, "node");
        Result<string?>[] read = [note, key, delay, at, node];
        var failed = run.IsError ? run.Error : read.Where(static r => r.IsError).Select(static r => r.Error).FirstOrDefault();
        if (failed is not null)
        {
            return McpResults.Failure(services, failed);
        }

        var caller = services.GetRequiredService<ICallerContextAccessor>().Current?.Launch;
        var request = new ArmWorkflowTimerRequest(run.Value, node.Value, Item(arguments), delay.Value, at.Value, note.Value, key.Value, By(services), caller);
        var answer = await services.GetRequiredService<IService<ArmWorkflowTimerRequest, ArmWorkflowTimerResponse>>().Handle(request, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static armed => $"{armed.TimerId} {armed.State} {armed.FireAt:O}");
    }

    private static int? Item(IDictionary<string, JsonElement>? arguments) =>
        arguments is not null && arguments.TryGetValue("item", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
