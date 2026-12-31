using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Client;
using Temporalio.Client.Interceptors;
using Temporalio.Exceptions;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>What the answerer learns from the real workflow when Temporal's reply to an answer is lost (issue 5659): the workflow still says which answer it took, also after the run ended and for a loop's item.</summary>
[Lane(TestLane.Integration)]
public sealed class TemporalGraphRunAnswererTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_workflow_says_which_answer_it_took_when_the_reply_was_lost_and_after_the_run_ended()
    {
        await using var rig = await GraphRig.StartAsync();
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("ask", "ask_owner", config: new JsonObject { ["question"] = "Ship?", ["choices"] = new JsonArray("yes", "no") })],
            [GraphRig.Edge("start", "ask")]));
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited);
        var answer = new GraphAnswer(started.RunId, NodeId.From("ask"), Text: null, "yes", "human:app");
        await Asked(rig, 1);
        var answerer = LosingReplies(rig);

        var before = await answerer.Taken(answer, Token);
        var lost = await answerer.Answer(answer, Token);
        _ = await rig.Final(started.RunId);
        var after = await answerer.Taken(answer with { Choice = "no", By = "human:other" }, Token);

        Assert.Null(before.Value);
        Assert.Equal(SindriErrors.EngineUnavailable.Code, lost.Error.Code);
        Assert.Equal(answer, after.Value);
    }

    [Fact]
    public async Task A_loop_items_taken_answer_is_read_from_its_batch_by_item()
    {
        await using var rig = await GraphRig.StartAsync();
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("each", "for_each", config: new JsonObject { ["items"] = "{{trigger.items}}" }),
                GraphRig.Node("ask", "ask_owner", config: new JsonObject { ["question"] = "Ship {{item}}?", ["choices"] = new JsonArray("yes", "no") }), GraphRig.Node("gather", "collect", config: new JsonObject { ["value"] = "{{ask.answer}}" })],
            [GraphRig.Edge("start", "each"), GraphRig.Edge("each", "ask"), GraphRig.Edge("ask", "gather")]));
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual","items":["a","b"]}""");
        await Asked(rig, 1);
        var first = new GraphAnswer(started.RunId, NodeId.From("ask"), Text: null, "yes", "human:app") { Item = 1, BatchWorkflow = rig.Questions.Posted[0].BatchWorkflow };
        var answerer = LosingReplies(rig);

        _ = await answerer.Answer(first, Token);
        await Asked(rig, 2);
        var one = await answerer.Taken(first, Token);
        var two = await answerer.Taken(first with { Item = 2 }, Token);

        Assert.Equal(first, one.Value);
        Assert.Null(two.Value);
    }

    [Fact]
    public async Task A_run_Temporal_does_not_know_can_not_be_asked()
    {
        await using var rig = await GraphRig.StartAsync();

        var taken = await LosingReplies(rig).Taken(new GraphAnswer(WorkflowRunId.Of(WorkflowSlug.From("gone"), 1, 1), NodeId.From("ask"), Text: null, "yes", "human:app"), Token);

        Assert.True(taken.IsError);
    }

    private static async Task Asked(GraphRig rig, int count)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (rig.Questions.Posted.Count < count)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }
    }

    private static TemporalGraphRunAnswerer LosingReplies(GraphRig rig)
    {
        var options = (TemporalClientOptions)rig.Client.Options.Clone();
        options.Interceptors = [.. options.Interceptors ?? [], new LosingReply()];
        ITemporalClient client = new TemporalClient(rig.Client.Connection, options);
        return new TemporalGraphRunAnswerer(_ => ValueTask.FromResult(Results.Success(client)));
    }

    // The update reaches the workflow and is done; only its reply never gets back.
    private sealed class LosingReply : IClientInterceptor
    {
        public ClientOutboundInterceptor InterceptClient(ClientOutboundInterceptor nextInterceptor) => new Outbound(nextInterceptor);

        private sealed class Outbound(ClientOutboundInterceptor next) : ClientOutboundInterceptor(next)
        {
            public override async Task<WorkflowUpdateHandle<TResult>> StartWorkflowUpdateAsync<TResult>(StartWorkflowUpdateInput input)
            {
                var taken = await base.StartWorkflowUpdateAsync<TResult>(input).ConfigureAwait(false);
                _ = await taken.GetResultAsync().ConfigureAwait(false);
                throw new RpcException(RpcException.StatusCode.Unavailable, "the reply was lost", rawStatus: null);
            }
        }
    }
}
