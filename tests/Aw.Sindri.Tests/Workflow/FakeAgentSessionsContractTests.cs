using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Testing.Workflow;
using Xunit;

namespace Aw.Sindri.Tests.Workflow;

[Lane(TestLane.Unit)]
public sealed class FakeAgentSessionsContractTests : AgentSessionsContract
{
    protected override ValueTask<IAgentSessions> Create() => ValueTask.FromResult<IAgentSessions>(new FakeAgentSessions());

    protected override ValueTask End(IAgentSessions sessions, LaunchId launch, SessionEndReason reason, int? exitCode)
    {
        ((FakeAgentSessions)sessions).End(launch, reason, exitCode);
        return ValueTask.CompletedTask;
    }

    protected override ValueTask EndByLimit(IAgentSessions sessions, LaunchId launch, LimitKind kind, long limit, long peak)
    {
        ((FakeAgentSessions)sessions).EndByLimit(launch, kind, limit, peak);
        return ValueTask.CompletedTask;
    }

    protected override ValueTask Spend(IAgentSessions sessions, LaunchId launch, int sample, long tokens)
    {
        ((FakeAgentSessions)sessions).Spend(launch, sample, tokens);
        return ValueTask.CompletedTask;
    }

    // A workflow's watch reads on its own thread while a test writes. Every writer spends its own sample on every launch.
    [Fact]
    public async Task Writers_and_readers_on_many_threads_lose_no_end_and_no_later_sample()
    {
        const int Writers = 4;
        var cancel = TestContext.Current.CancellationToken;
        var sessions = new FakeAgentSessions();
        LaunchId[] launches = [.. Enumerable.Range(1, 2_000).Select(static n => LaunchId.From(string.Create(CultureInfo.InvariantCulture, $"LCH-{n:D32}")))];
        using var start = new Barrier(Writers);

        Task[] writing = [.. Enumerable.Range(1, Writers).Select(sample => Task.Factory.StartNew(
            async () =>
            {
                start.SignalAndWait(cancel);
                foreach (var launch in launches)
                {
                    sessions.Spend(launch, sample, sample * 100);
                    sessions.End(launch, SessionEndReason.Lost);
                    _ = await sessions.Watch(launch, cancel);
                    _ = await sessions.Usage(launch, cancel);
                }
            },
            cancel,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap())];
        await Task.WhenAll(writing);

        var wrong = 0;
        foreach (var launch in launches)
        {
            var state = await sessions.Watch(launch, cancel);
            var spent = await sessions.Usage(launch, cancel);
            wrong += state.Value.IsLive || spent.Value != Writers * 100 ? 1 : 0;
        }

        Assert.Equal(0, wrong);
    }
}
