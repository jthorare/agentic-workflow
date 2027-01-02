using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Templates;

namespace Aw.Sindri.Tests.Graph.Ops;

[Lane(TestLane.Unit)]
public sealed class BoardProofTemplatesTests
{
    [Fact]
    public void Every_workflow_is_made_for_the_boards_repo_and_no_placeholder_is_left()
    {
        var made = BoardProofTemplates.For("shop", """/work/my "shop" """.Trim());

        Assert.Equal(["build-proof", "review-2x", "proof-gate", "merge-proven", "close-proof"], made.Select(static t => t.Stage), StringComparer.Ordinal);
        Assert.All(made, static t =>
        {
            var text = GraphJson.Write(t.Spec);
            Assert.DoesNotContain("@board.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("agentic-workflow", text, StringComparison.Ordinal);
        });
        Assert.Equal("""/work/my "shop" """.Trim(), made[^1].Spec.Nodes.Single(static n => n.Type == "command_gate").Config["cwd"]!.GetValue<string>());
        Assert.All(made[0].Spec.Nodes.Concat(made[1].Spec.Nodes).Where(static n => n.Type.StartsWith("run_", StringComparison.Ordinal) && n.Config.ContainsKey("repo")), static n => Assert.Equal("shop", n.Config["repo"]!.GetValue<string>()));
    }

    [Fact]
    public void The_workflows_it_turns_on_start_no_agent_and_call_no_model()
    {
        string[] models = ["run_agent", "run_skill", "prompt"];

        Assert.All(BoardProofTemplates.For("shop", "/work/shop").Where(static t => t.TurnsOn), t => Assert.DoesNotContain(t.Spec.Nodes, n => models.Contains(n.Type, StringComparer.Ordinal)));
    }

    [Fact]
    public void A_merge_with_the_owners_yes_names_the_question_only_a_person_may_answer()
    {
        var merge = BoardProofTemplates.For("shop", "/work/shop").Single(static t => t.Stage == BoardProofTemplates.Merge).Spec;

        var ask = Assert.Single(merge.Nodes, static n => n.Type == "ask_owner");
        Assert.True(ask.Config["humanOnly"]!.GetValue<bool>());
        Assert.Equal([null, ask.Id.Value], merge.Nodes.Where(static n => n.Type == "board_card_merge").Select(static n => n.Config["approvalNode"]?.GetValue<string>()), StringComparer.Ordinal);
    }
}
