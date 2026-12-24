using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.InboxTriage;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>The host loop that runs the queued triage dispatches (Boards PR 7): a queued question reaches the dispatcher with its attempt, a failing one stops nothing, and the caller of "Schedule" never waits.</summary>
[Lane(TestLane.Unit)]
public sealed class InboxTriageDispatchHostTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_queued_question_reaches_the_dispatcher_with_its_attempt_even_after_an_earlier_one_threw()
    {
        var queue = new InboxTriageQueue();
        var dispatcher = new Dispatcher();
        using var host = new InboxTriageDispatchHost(queue, dispatcher, new ViewsHarness().Views, new FakeTimeProvider(), NullLogger<InboxTriageDispatchHost>.Instance);
        await host.StartAsync(Token);

        queue.Schedule(Question("boom"), attempt: 1);
        queue.Schedule(Question("Which style?"), attempt: 2);
        var seen = await dispatcher.Next("Which style?");
        await host.StopAsync(Token);

        Assert.Equal(2, seen);
    }

    [Fact]
    public async Task The_sweep_queues_every_open_question_at_start_and_again_every_five_minutes_and_skips_held_and_settled_ones()
    {
        var rig = await TriageRig.Start();
        var open = await rig.Question(await rig.AskerRun(), "Which style?", "short");
        _ = await rig.Question(await rig.AskerRun(), "Push the branch?", "yes", "no");
        var dispatcher = new CountingDispatcher();
        var clock = new FakeTimeProvider();
        using var host = new InboxTriageDispatchHost(new InboxTriageQueue(), dispatcher, rig.V.Views, clock, NullLogger<InboxTriageDispatchHost>.Instance);
        await host.StartAsync(Token);

        await dispatcher.WaitFor(1);
        clock.Advance(InboxTriageDispatchHost.SweepEvery);
        await dispatcher.WaitFor(2);
        await host.StopAsync(Token);

        Assert.All(dispatcher.Keys, k => Assert.Equal(open, k));
    }

    [Fact]
    public void Schedule_returns_at_once_whatever_the_dispatcher_does()
    {
        var queue = new InboxTriageQueue();

        queue.Schedule(Question("Which style?"), attempt: 1);

        Assert.True(queue.Reader.TryRead(out var queued));
        Assert.Equal(("Which style?", 1), (queued.Question.Question, queued.Attempt));
    }

    private static WorkflowQuestionPayload Question(string text) =>
        new(WorkflowRunId.From("morning-check@1:1"), NodeId.From("ask"), text, [], Default: null, TimeoutAt: null, "service:workflow");

    private sealed class Dispatcher : IInboxTriageDispatcher
    {
        private readonly TaskCompletionSource<(string Text, int Attempt)> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<Result<TriageDispatch>> Dispatch(WorkflowQuestionPayload question, int attempt, CancellationToken cancellationToken)
        {
            if (string.Equals(question.Question, "boom", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("the dispatcher failed");
            }

            _ = _done.TrySetResult((question.Question, attempt));
            return ValueTask.FromResult<Result<TriageDispatch>>(TriageDispatch.Started);
        }

        public async Task<int> Next(string text)
        {
            var (seen, attempt) = await _done.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
            Assert.Equal(text, seen);
            return attempt;
        }
    }

    private sealed class CountingDispatcher : IInboxTriageDispatcher
    {
        private readonly List<string> _keys = [];

        public IReadOnlyList<string> Keys
        {
            get
            {
                lock (_keys)
                {
                    return [.. _keys];
                }
            }
        }

        public ValueTask<Result<TriageDispatch>> Dispatch(WorkflowQuestionPayload question, int attempt, CancellationToken cancellationToken)
        {
            lock (_keys)
            {
                _keys.Add(TriageRules.KeyOf(question.Run, question.Node, question.Item));
            }

            return ValueTask.FromResult<Result<TriageDispatch>>(TriageDispatch.Deduplicated);
        }

        public async Task WaitFor(int count)
        {
            for (var i = 0; i < 400 && Keys.Count < count; i++)
            {
                await Task.Delay(10, Token);
            }

            Assert.True(Keys.Count >= count);
        }
    }
}
