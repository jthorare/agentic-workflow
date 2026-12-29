using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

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

    // why: a test ends sessions and records spend on its own thread while a watch polls on another (issue 7074).
    // Enough other launches make the fake's tables grow many times under the reads, so an unsafe table is caught in one run.
    [Fact]
    public async Task A_read_while_a_test_writes_still_sees_what_was_recorded()
    {
        var sessions = new FakeAgentSessions();
        sessions.End(A.FirstLaunchId, SessionEndReason.Exit, 3);
        sessions.Spend(A.FirstLaunchId, 1, 7);
        using var written = new CancellationTokenSource();
        var reads = Task.Run(
            async () =>
            {
                while (!written.IsCancellationRequested)
                {
                    var state = await sessions.Watch(A.FirstLaunchId, TestContext.Current.CancellationToken);
                    var spent = await sessions.Usage(A.FirstLaunchId, TestContext.Current.CancellationToken);
                    if (state.Value.IsLive || spent.Value != 7)
                    {
                        return false;
                    }
                }

                return true;
            },
            TestContext.Current.CancellationToken);

        try
        {
            for (var i = 2; i < 300_000 && !reads.IsCompleted; i++)
            {
                var other = LaunchId.From("LCH-" + i.ToString("x32", CultureInfo.InvariantCulture));
                sessions.End(other, SessionEndReason.Lost);
                sessions.Spend(other, 1, 1);
            }
        }
        finally
        {
            await written.CancelAsync();
        }

        Expect.True(await reads);
    }
}
