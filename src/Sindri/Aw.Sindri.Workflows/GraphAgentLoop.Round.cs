using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

// One round of the wait on a session.
internal sealed partial class GraphAgentLoop
{
    private static Task Sync(Session session, AgentWait wait, bool held) => session.Poll?.Sync(wait, held) ?? Task.CompletedTask;

    // One round of the wait: until a report, the session's end a change of the permission prompt or of who holds the node; with the clock running (nobody holds it) also until the time left is up. False when the time ran out.
    private static async Task<bool> Round(RoundWait round, AgentAskPoll? poll, Func<bool> fired)
    {
        var (wait, watch, held, remaining) = round;
        bool Ready() => wait.Report is not null || watch.IsCompleted || wait.TakenOver != held || poll?.Done == true || fired();
        if (held)
        {
            await Workflow.WaitConditionAsync(Ready).ConfigureAwait(true);
            return true;
        }

        return await Workflow.WaitConditionAsync(Ready, remaining).ConfigureAwait(true);
    }

    private sealed record RoundWait(AgentWait Wait, Task Watch, bool Held, TimeSpan Remaining);
}
