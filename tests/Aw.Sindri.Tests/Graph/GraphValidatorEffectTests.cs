using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.Graph;

/// <summary>A node's 'effect' is one of the four words of teams seam 5; a node without the field keeps its block's own.</summary>
[Lane(TestLane.Unit)]
public sealed class GraphValidatorEffectTests
{
    [Theory]
    [InlineData("read")]
    [InlineData("keyed")]
    [InlineData("checked")]
    [InlineData("once")]
    [InlineData(null)]
    public void The_four_words_and_no_field_pass(string? effect)
    {
        var spec = Spec([Trigger("daily"), Prompt("tell", "hi") with { Effect = effect }], [Edge("daily", "tell")]);

        var result = Validator().Validate(spec, GraphMode.Activate);

        Assert.DoesNotContain(result.Findings, f => f.Code == "GRAPH-NODE-006");
    }

    [Fact]
    public void Another_word_is_refused_on_the_effect_field()
    {
        var spec = Spec([Trigger("daily"), Notify("tell", "hi") with { Effect = "safe" }], [Edge("daily", "tell")]);

        var result = Validator().Validate(spec, GraphMode.Activate);

        var finding = Assert.Single(result.Findings, f => f.Code == "GRAPH-NODE-006");
        Assert.Equal("effect", finding.Field);
        Assert.Contains("'safe' is not an 'effect' value: use read, keyed, checked or once", finding.ToString(), StringComparison.Ordinal);
        Assert.False(result.Passed);
    }

    [Theory]
    [InlineData("checked", "read", true)]
    [InlineData("checked", "keyed", true)]
    [InlineData("checked", "once", false)]
    [InlineData("keyed", "read", true)]
    [InlineData("keyed", "checked", false)]
    [InlineData("once", "checked", true)]
    [InlineData("read", "read", false)]
    public void A_step_may_be_stricter_than_its_block_and_never_weaker(string block, string effect, bool refused)
    {
        var step = new GraphNode(NodeId.From("act"), "act", Title: null, [], Effect: effect);
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal) { ["act"] = new ActBlock("act", block) };

        var result = Validator(blocks: blocks).Validate(Spec([Trigger("daily"), step], [Edge("daily", "act")]), GraphMode.Draft);

        Assert.Equal(refused, result.Findings.Any(static f => f.Code == "GRAPH-NODE-007"));
    }

    [Fact]
    public void The_validator_asks_the_block_which_words_a_step_may_say()
    {
        var step = new GraphNode(NodeId.From("act"), "act", Title: null, [], Effect: "read");
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal) { ["act"] = new ActBlock("act", "once", AlsoAllows: "read") };

        var result = Validator(blocks: blocks).Validate(Spec([Trigger("daily"), step], [Edge("daily", "act")]), GraphMode.Draft);

        Assert.DoesNotContain(result.Findings, static f => f.Code == "GRAPH-NODE-007");
    }

    [Theory]
    [InlineData(typeof(PromptBlock), "read", "read", true)]
    [InlineData(typeof(NotifyBlock), "keyed", "read", false)]
    [InlineData(typeof(MetaGateRunBlock), "checked", "keyed", false)]
    [InlineData(typeof(LinearMoveStateBlock), "checked", "read", false)]
    [InlineData(typeof(CallToolBlock), "once", "read", false)]
    [InlineData(typeof(CommandGateBlock), "once", "read", true)]
    public void The_blocks_declare_their_words(Type type, string word, string asked, bool allowed)
    {
        // why: these members are constants, so the block needs none of its ports
        var block = (IGraphBlockType)RuntimeHelpers.GetUninitializedObject(type);

        Assert.Equal(word, block.Effect);
        Assert.Equal(allowed, block.AllowsEffect(asked));
    }

    [Fact]
    public void A_file_without_effect_reads_and_writes_no_effect_member()
    {
        var spec = GraphJson.Parse("""{"version":1,"name":"Old","nodes":[{"id":"start","type":"manual","config":{}}],"edges":[]}""").Value;

        Assert.Null(spec.Nodes[0].Effect);
        Assert.DoesNotContain("effect", GraphJson.Write(spec), StringComparison.Ordinal);
    }

    [Fact]
    public void A_node_keeps_its_effect_through_a_write_and_a_read()
    {
        var spec = GraphJson.Parse("""{"version":1,"name":"New","nodes":[{"id":"start","type":"manual","config":{},"effect":"read"}],"edges":[]}""").Value;

        Assert.Equal(GraphEffect.Read, GraphJson.Parse(GraphJson.Write(spec)).Value.Nodes[0].Effect);
    }

    private sealed record ActBlock(string Type, string Effect, string? AlsoAllows = null) : IGraphBlockType
    {
        public bool AllowsEffect(string effect) => string.Equals(effect, AlsoAllows, StringComparison.Ordinal) || GraphEffect.IsAtLeast(effect, Effect);

        public string Title => Type;

        public BlockGroup Group => BlockGroup.Logic;

        public bool IsTrigger => false;

        public BlockSchema Config { get; } = new([]);

        public string Example => "{}";

        public BlockOutputs OutputsFor(JsonObject config) => new(new Dictionary<string, string>(StringComparer.Ordinal));
    }
}
