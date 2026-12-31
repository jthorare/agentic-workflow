namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>The override behind <see cref="TransitiveStep"/>: it waits on the thread pool's timer (an ARCH-WF-001 fixture).</summary>
internal sealed class DelayedStep : TransitiveStep
{
    /// <inheritdoc/>
    public override Task PauseAsync(CancellationToken token) => Task.Delay(1, token);
}
