using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.InboxTriage;
using Aw.Sindri.Host.Server;
using Microsoft.Extensions.Logging.Abstractions;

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
        using var host = new InboxTriageDispatchHost(queue, dispatcher, NullLogger<InboxTriageDispatchHost>.Instance);
        await host.StartAsync(Token);

        queue.Schedule(Question("boom"), attempt: 1);
        queue.Schedule(Question("Which style?"), attempt: 2);
        var seen = await dispatcher.Next("Which style?");
        await host.StopAsync(Token);

        Assert.Equal(2, seen);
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
}
