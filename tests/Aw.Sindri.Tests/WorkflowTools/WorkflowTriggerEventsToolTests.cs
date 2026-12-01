using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Mcp;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.WorkflowTools;

/// <summary>workflow_trigger_events (#3032): one call to the service GET /sindri/workflows/trigger-events calls; the events' text is provider text and comes back fenced.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowTriggerEventsToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, JsonElement> Arguments(params (string Name, object Value)[] pairs) =>
        pairs.ToDictionary(static p => p.Name, static p => JsonSerializer.SerializeToElement(p.Value), StringComparer.Ordinal);

    private static ServiceProvider Services(Seen seen) =>
        new ServiceCollection().AddSingleton(AwJson.CreateOptions(SindriJsonContext.Default)).AddSingleton<IService<ListTriggerEventsRequest, ListTriggerEventsResponse>>(seen).BuildServiceProvider();

    [Fact]
    public async Task The_tool_passes_kind_connection_filter_and_limit_to_the_service_and_summarises_the_count()
    {
        var seen = new Seen();
        await using var services = Services(seen);

        var result = await WorkflowTriggerEventsTool.Call(services, Arguments(("kind", "github.pr.merged"), ("connection", "github:work"), ("filter", "trigger.repo == \"acme/api\""), ("limit", 5)), Token);

        Assert.True(result.IsError != true);
        Assert.Equal(new ListTriggerEventsRequest("github.pr.merged", "github:work", "trigger.repo == \"acme/api\"", 5), seen.Request);
        Assert.Contains("1 events of github.pr.merged", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tool_fences_an_events_summary_and_payload_as_untrusted()
    {
        await using var services = Services(new Seen());

        var result = await WorkflowTriggerEventsTool.Call(services, Arguments(("kind", "github.pr.merged")), Token);

        var event0 = JsonNode.Parse(result.StructuredContent!.Value.GetRawText())!["events"]![0]!;
        var summary = event0["summary"]!.GetValue<string>();
        Assert.Contains("acme/api#1 Fix (ada)", summary, StringComparison.Ordinal);
        Assert.Contains("untrusted", summary, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual("acme/api#1 Fix (ada)", summary, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_call_without_a_kind_is_refused_and_asks_nothing()
    {
        var seen = new Seen();
        await using var services = Services(seen);

        var result = await WorkflowTriggerEventsTool.Call(services, arguments: null, Token);

        Assert.True(result.IsError);
        Assert.Null(seen.Request);
    }

    [Fact]
    public void The_tool_is_listed_and_read_only()
    {
        Assert.Equal("workflow_trigger_events", WorkflowTriggerEventsTool.Tool.Name);
        Assert.True(WorkflowTriggerEventsTool.Tool.Annotations?.ReadOnlyHint);
    }

    private sealed class Seen : IService<ListTriggerEventsRequest, ListTriggerEventsResponse>
    {
        public ListTriggerEventsRequest? Request { get; private set; }

        public ValueTask<Result<ListTriggerEventsResponse>> Handle(ListTriggerEventsRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return ValueTask.FromResult(Results.Success(new ListTriggerEventsResponse(request.Kind!, [new TriggerEventView("github:1", "github:work", DateTimeOffset.UnixEpoch, "acme/api#1 Fix (ada)", [], WouldMatch: true)], Example: null)));
        }
    }
}
