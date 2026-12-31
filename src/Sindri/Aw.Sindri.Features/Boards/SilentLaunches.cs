using System.Collections.Concurrent;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The launches whose ended agent is known to have written no conversation, kept for the life of the process: the look goes through every transcript
/// folder, and an agent that has ended writes none later.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class SilentLaunches
{
    private readonly ConcurrentDictionary<LaunchId, bool> _known = new();

    internal async ValueTask<bool> Is(LaunchRow launch, CardAgentProof proof, CancellationToken cancellationToken)
    {
        if (_known.ContainsKey(launch.Id))
        {
            return true;
        }

        var silent = await proof.NoConversation(launch, cancellationToken).ConfigureAwait(false);
        if (silent)
        {
            _ = _known.TryAdd(launch.Id, value: true);
        }

        return silent;
    }
}
