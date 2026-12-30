using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Composes multiple <see cref="IAgentTrust"/> adapters so a worktree is trusted and cleaned up across every supported agent CLI.</summary>
/// <param name="adapters">The adapters to run in order.</param>
internal sealed class CompositeAgentTrust(params IAgentTrust[] adapters) : IAgentTrust
{
    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Trust(string directory, CancellationToken cancellationToken)
    {
        foreach (var adapter in adapters)
        {
            var result = await adapter.Trust(directory, cancellationToken).ConfigureAwait(false);
            if (result.IsError)
            {
                return result.Error;
            }
        }

        return Results.Ok();
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Untrust(string directory, CancellationToken cancellationToken)
    {
        Error? first = null;
        foreach (var adapter in adapters)
        {
            var result = await adapter.Untrust(directory, cancellationToken).ConfigureAwait(false);
            if (result.IsError && first is null)
            {
                first = result.Error;
            }
        }

        return first ?? Results.Ok();
    }
}
