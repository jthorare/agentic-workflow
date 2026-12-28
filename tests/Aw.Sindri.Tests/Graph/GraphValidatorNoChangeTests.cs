using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.Graph.Blocks;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.Graph;

[Lane(TestLane.Unit)]
public sealed class GraphValidatorNoChangeTests
{
    private const string Code = "GRAPH-NOCHANGE-001";

    [Theory]
    [InlineData("address-review", "done", true)]
    [InlineData("address-review", "noChange", false)]
    [InlineData("review", "done", false)]
    [InlineData("address-review", null, false)]
    public void Only_a_step_that_can_change_nothing_and_goes_on_without_a_noChange_edge_gets_the_warning(string skill, string? edge, bool warned)
    {
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
        {
            ["run_skill"] = new RunSkillBlock(new SkillBlocksStub(SkillFixtures.Review, SkillFixtures.Review with { Name = "address-review" })),
        };
        var fix = new GraphNode(NodeId.From("fix"), "run_skill", Title: null, new JsonObject { ["skill"] = skill, ["repo"] = "app" });
        var spec = Spec([Trigger("daily"), fix, Notify("tell", "done")], edge is null ? [Edge("daily", "fix"), Edge("daily", "tell")] : [Edge("daily", "fix"), Edge("fix", "tell", edge)]);

        var result = Validator(blocks: blocks).Validate(spec, GraphMode.Activate);

        Assert.Equal(warned ? [GraphSeverity.Warning] : [], result.Findings.Where(f => f.Code == Code).Select(static f => f.Severity));
    }
}
