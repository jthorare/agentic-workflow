namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>The implementation behind <see cref="ITransitiveWait"/>: it waits on the thread pool's timer (an ARCH-WF-001 fixture).</summary>
internal sealed class TransitiveWait : ITransitiveWait
{
    /// <inheritdoc/>
    public Task PauseAsync(CancellationToken token) => Task.Delay(1, token);
}
