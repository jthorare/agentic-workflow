namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>Code that only a delegate or the Temporal SDK calls, so no workflow method names it: the marker puts it in scope (an ARCH-WF-001 fixture).</summary>
[WorkflowSchedulerCode]
internal static class MarkedHelper
{
    internal static Task PauseAsync(CancellationToken token) => Task.Delay(1, token);
}
