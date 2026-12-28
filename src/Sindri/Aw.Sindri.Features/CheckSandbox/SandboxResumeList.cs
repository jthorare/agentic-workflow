using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.CheckSandbox;

/// <summary>The Steps Check again would resume: the instances parked on a sandbox code, oldest first (sandbox spec §6, §8). All of them: no count of sessions holds one back.</summary>
/// <param name="parks">The parked instances.</param>
internal sealed class SandboxResumeList(ISandboxParks parks)
{
    /// <summary>Lists them.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The instances to resume.</returns>
    public async ValueTask<IReadOnlyList<WorkflowInstanceId>> Next(CancellationToken cancellationToken) =>
        [.. (await NextParked(cancellationToken).ConfigureAwait(false)).Select(static p => p.Instance)];

    /// <summary>Lists them with what the parks know about each: when it parked and which item it runs for.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The parks to resume, in the same order as <see cref="Next"/>.</returns>
    public async ValueTask<IReadOnlyList<ParkedOnSandbox>> NextParked(CancellationToken cancellationToken)
    {
        var parked = await parks.Parked(cancellationToken).ConfigureAwait(false);
        return [.. parked.OrderBy(static p => p.Since)];
    }
}
