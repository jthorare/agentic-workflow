namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>What the transitive workflow waits through: the call names only this interface (an ARCH-WF-001 fixture).</summary>
internal interface ITransitiveWait
{
    /// <summary>Waits.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The wait.</returns>
    public Task PauseAsync(CancellationToken token);
}
