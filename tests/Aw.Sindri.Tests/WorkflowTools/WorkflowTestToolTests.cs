using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.TestWorkflow;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Mcp;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.WorkflowTools;

/// <summary>workflow_test (Workflows page spec §8; #3198): one call to the test service the route calls, as the caller; it starts the test and answers the run.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowTestToolTests
{
    private const string ArgumentsInvalid = "SND-CONTEXT-022";
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, JsonElement> Arguments(params (string Name, object Value)[] pairs) =>
        pairs.ToDictionary(static p => p.Name, static p => JsonSerializer.SerializeToElement(p.Value), StringComparer.Ordinal);

    private static JsonNode Structured(CallToolResult result) => JsonNode.Parse(result.StructuredContent!.Value.GetRawText())!;   // why: every tool result carries structuredContent

    private static ServiceProvider Services(Tests tests) =>
        new ServiceCollection().AddSingleton(AwJson.CreateOptions(SindriJsonContext.Default))
            .AddSingleton<ICallerContextAccessor>(new AsyncLocalCallerContextAccessor(new SequentialIdGenerator()))
            .AddSingleton<IService<TestWorkflowRequest, TestWorkflowResponse>>(tests).BuildServiceProvider();

    [Fact]
    public async Task The_tool_is_listed_with_an_object_schema_that_needs_only_the_slug()
    {
        var tool = Assert.Single(Host.Mcp.WorkflowTools.All, static t => t.Name == Host.Mcp.WorkflowTools.Test);
        var schema = JsonNode.Parse(tool.InputSchema.GetRawText())!;

        Assert.Equal("object", schema["type"]!.GetValue<string>());
        Assert.Equal(["slug"], schema["required"]!.AsArray().Select(static r => r!.GetValue<string>()), StringComparer.Ordinal);
        Assert.All(new[] { "slug", "revision", "trigger", "withModel", "withAgents" }, name => Assert.NotNull(schema["properties"]?[name]));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_call_with_only_a_slug_asks_for_the_fenced_test_of_the_newest_revision()
    {
        var tests = new Tests();
        await using var services = Services(tests);

        var result = await Host.Mcp.WorkflowTools.Call(Host.Mcp.WorkflowTools.Test, services, Arguments(("slug", "morning-check")), Token);

        Assert.True(result.IsError != true);
        var asked = Assert.Single(tests.Asked);
        Assert.Equal((_slug, null, null, false, false), (asked.Slug, asked.Revision, asked.Trigger, asked.WithModel, asked.WithAgents));
    }

    [Fact]
    public async Task The_arguments_reach_the_service()
    {
        var tests = new Tests();
        await using var services = Services(tests);

        _ = await Host.Mcp.WorkflowTools.Call(Host.Mcp.WorkflowTools.Test, services,
            Arguments(("slug", "morning-check"), ("revision", 2), ("trigger", new { pr = 7 }), ("withModel", true), ("withAgents", true)), Token);

        var asked = Assert.Single(tests.Asked);
        Assert.Equal(2, asked.Revision);
        Assert.Equal(7, JsonNode.Parse(asked.Trigger!)!["pr"]!.GetValue<int>());
        Assert.True(asked.WithModel);
        Assert.True(asked.WithAgents);
    }

    [Fact]
    public async Task The_answer_names_the_run_the_test_started()
    {
        var tests = new Tests();
        await using var services = Services(tests);

        var result = await Host.Mcp.WorkflowTools.Call(Host.Mcp.WorkflowTools.Test, services, Arguments(("slug", "morning-check")), Token);

        Assert.True(result.IsError != true);
        var answer = Structured(result);
        Assert.Equal("morning-check@2:1000000000", answer["run"]!.GetValue<string>());
        Assert.Equal("test", answer["mode"]!.GetValue<string>());
        Assert.Equal(2, answer["revision"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_refusal_of_the_service_is_the_tools_error()
    {
        var tests = new Tests { Refuse = SindriErrors.AuthRefused.With("a session can run the fenced test only") };
        await using var services = Services(tests);

        var result = await Host.Mcp.WorkflowTools.Call(Host.Mcp.WorkflowTools.Test, services, Arguments(("slug", "morning-check"), ("withAgents", true)), Token);

        Assert.True(result.IsError);
        Assert.Equal("SND-AUTH-002", Structured(result)["code"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("revision", 0)]
    [InlineData("revision", "latest")]
    [InlineData("trigger", "text")]
    [InlineData("withModel", "yes")]
    [InlineData("withAgents", 1)]
    [InlineData("triggerEvent", "evt-1")]
    [InlineData("pins", "none")]
    public async Task A_bad_or_unknown_argument_is_refused_before_the_service(string name, object value)
    {
        var tests = new Tests();
        await using var services = Services(tests);

        var result = await Host.Mcp.WorkflowTools.Call(Host.Mcp.WorkflowTools.Test, services, Arguments(("slug", "morning-check"), (name, value)), Token);

        Assert.True(result.IsError);
        Assert.Equal(ArgumentsInvalid, Structured(result)["code"]!.GetValue<string>());
        Assert.Empty(tests.Asked);
    }

    [Fact]
    public async Task A_missing_slug_is_refused()
    {
        var tests = new Tests();
        await using var services = Services(tests);

        var result = await Host.Mcp.WorkflowTools.Call(Host.Mcp.WorkflowTools.Test, services, arguments: null, Token);

        Assert.True(result.IsError);
        Assert.Empty(tests.Asked);
    }

    /// <summary>Records what it was asked and starts the test of revision 2, or refuses.</summary>
    private sealed class Tests : IService<TestWorkflowRequest, TestWorkflowResponse>
    {
        public List<TestWorkflowRequest> Asked { get; } = [];

        public Error? Refuse { get; init; }

        public ValueTask<Result<TestWorkflowResponse>> Handle(TestWorkflowRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return ValueTask.FromResult(Refuse is { } error
                ? (Result<TestWorkflowResponse>)error
                : new TestWorkflowResponse(WorkflowRunId.Of(request.Slug, 2, 1_000_000_000), request.Slug, 2, "test"));
        }
    }
}
