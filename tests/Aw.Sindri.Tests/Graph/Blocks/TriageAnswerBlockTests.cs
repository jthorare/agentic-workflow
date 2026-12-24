using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'triage_answer' block: it leaves by 'answered' or 'held', and its config can name no authority.</summary>
[Lane(TestLane.Unit)]
public sealed class TriageAnswerBlockTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_answered_question_leaves_by_answered_with_the_answer()
    {
        var port = new Port(new TriageAnswered(TriageOutcome.Answered, TriageRisk.Low, "short"));

        var result = await new TriageAnswerBlock(port).Execute(BlockFakes.Context(new JsonObject { ["key"] = "question:a@1:1:ask", ["choice"] = "short" }), Token);

        Assert.Equal(["answered"], result.Value.Taken);
        Assert.Equal(("low", "short"), (result.Value.Outputs["risk"]!.GetValue<string>(), result.Value.Outputs["answer"]!.GetValue<string>()));
        Assert.Equal(new TriageAnswerAsk("question:a@1:1:ask", Text: null, "short"), port.Asked);
    }

    [Fact]
    public async Task A_held_question_leaves_by_held()
    {
        var port = new Port(new TriageAnswered(TriageOutcome.Held, TriageRisk.High, Answer: null));

        var result = await new TriageAnswerBlock(port).Execute(BlockFakes.Context(new JsonObject { ["key"] = "question:a@1:1:ask", ["choice"] = "yes" }), Token);

        Assert.Equal(["held"], result.Value.Taken);
    }

    [Fact]
    public async Task A_refusal_fails_the_node()
    {
        var port = new Port(SindriErrors.AuthRefused.With("no"));

        var result = await new TriageAnswerBlock(port).Execute(BlockFakes.Context(new JsonObject { ["key"] = "question:a@1:1:ask", ["text"] = "x" }), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
    }

    [Fact]
    public void A_choice_and_a_text_together_are_a_config_problem()
    {
        var problems = new TriageAnswerBlock(new Port(new TriageAnswered(TriageOutcome.Held, TriageRisk.High, Answer: null))).CheckConfig(new JsonObject { ["key"] = "k", ["choice"] = "a", ["text"] = "b" });

        Assert.Equal("text", Assert.Single(problems).Field);
    }

    private sealed class Port(Result<TriageAnswered> answer) : ITriageAnswerPort
    {
        public TriageAnswerAsk? Asked { get; private set; }

        public ValueTask<Result<TriageAnswered>> Answer(WorkflowRunId run, TriageAnswerAsk ask, CancellationToken cancellationToken)
        {
            Asked = ask;
            return ValueTask.FromResult(answer);
        }
    }
}
