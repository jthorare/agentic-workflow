namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>A base step that only yields a finished task: the call names this type, and the banned call is in an override (an ARCH-WF-001 fixture).</summary>
internal class TransitiveStep
{
    /// <summary>Waits.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The wait.</returns>
    public virtual Task PauseAsync(CancellationToken token) => Task.CompletedTask;
}
