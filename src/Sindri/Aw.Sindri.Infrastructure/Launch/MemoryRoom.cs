using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The computer's own memory against the least the profile asks for (workflow.agent.minFreeMemory).</summary>
/// <param name="available">The available memory in bytes, or null when it can't be read.</param>
/// <param name="needed">The least memory a start needs; 0 turns the check off.</param>
internal sealed class MemoryRoom(Func<CancellationToken, ValueTask<long?>> available, Func<CancellationToken, ValueTask<long>> needed) : IMemoryRoom
{
    /// <inheritdoc/>
    public async ValueTask<string?> Waits(CancellationToken cancellationToken)
    {
        var least = await needed(cancellationToken).ConfigureAwait(false);
        var free = least > 0 ? await available(cancellationToken).ConfigureAwait(false) : null;
        return free < least ? MemoryHold.Sentence(free.Value, least) : null;
    }
}
