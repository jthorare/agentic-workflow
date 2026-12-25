using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflow;

/// <summary>Issue 6397: a workflow read says which payload fields the shown revision reads, so Run now can ask for them.</summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowPayloadReadsTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");
    private readonly InMemoryWorkflowStore _workflows = new(new FakeTimeProvider());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"prompt":"nothing to read"}""", "", false)]
    [InlineData("""{"cardId":"{{trigger.payload.cardId}}"}""", "cardId", false)]
    [InlineData("""{"a":"{{ trigger.payload.spec }} and {{trigger.payload.cardId}}","b":["{{trigger.payload.cardId}}"],"c":{"d":"{{trigger.payload.pr.number}}"}}""", "cardId,pr,spec", false)]
    [InlineData("""{"input":"{\"request\":{{trigger.payload}},\"v\":{{trigger.payload.revision}}}"}""", "revision", true)]
    [InlineData("""{"input":"{{trigger}}"}""", "", true)]
    [InlineData("""{"input":"{{trigger.kind}} {{trigger.by}} {{card.payload}}"}""", "", false)]
    public async Task The_names_are_the_first_level_of_every_payload_reference(string config, string names, bool whole)
    {
        var reads = await ReadsOf(Node("step", "notify", config));

        Assert.Equal(names, string.Join(',', reads.Names));
        Assert.Equal(whole, reads.Whole);
    }

    [Fact]
    public async Task A_condition_reads_without_braces_and_a_code_body_is_not_read()
    {
        var reads = await ReadsOf(
            Node("check", "condition", """{"when":"trigger.payload.kind == \"bug\" and exists(trigger.payload.spec)"}"""),
            Node("run", "code", """{"code":"// {{trigger.payload.ignored}}"}"""));

        Assert.Equal("kind,spec", string.Join(',', reads.Names));
        Assert.False(reads.Whole);
    }

    private static GraphNode Node(string id, string type, string config) => new(NodeId.From(id), type, Title: null, JsonNode.Parse(config)!.AsObject());

    private async Task<PayloadReads> ReadsOf(params GraphNode[] nodes)
    {
        var spec = new GraphSpec(Version: 1, "Morning check", Description: null, Concurrency: null, Resources: null, Nodes: nodes, Edges: []);
        _ = (await _workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        var service = new GetWorkflowService(_workflows, new NoBlocks(), new FakeTimeProvider(), new InMemoryWorkflowRunStore(new FakeTimeProvider()));

        return (await service.Handle(new GetWorkflowRequest(_slug), Token)).Value.PayloadReads;
    }

    private sealed class NoBlocks : IGraphBlockCatalog
    {
        public IReadOnlyDictionary<string, IGraphBlockType> Types { get; } = new Dictionary<string, IGraphBlockType>(StringComparer.Ordinal);
    }
}
