using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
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
        var spec = Spec([Trigger("daily"), Notify("tell", "hi") with { Effect = effect }], [Edge("daily", "tell")]);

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
}
