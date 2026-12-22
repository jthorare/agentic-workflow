using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// What the publication activities do (SND-REVIEW-HEAD): an address-review session ending says nothing about the PR, so the node is done only once the PR's head holds its fix. A push that is still on
/// its way, was refused or failed looks the same here (the head lacks the commit), and so does somebody else's push; all of them keep the node waiting. It only reads, so a restarted worker just reads again.
/// </summary>
/// <param name="heads">Reads the PR head.</param>
/// <param name="options">How often to read it.</param>
internal sealed class SkillPublicationWatching(IPrHead heads, AgentRuntimeOptions options)
{
    /// <summary>Reads once.</summary>
    /// <param name="ask">The fix looked for.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The head and whether it holds the fix; a head of null when origin couldn't be read.</returns>
    public async Task<PrPublicationState> Check(PrPublication ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var read = await heads.Read(ask.RepoPath, ask.Number, ask.Commit, cancellationToken).ConfigureAwait(false);
        return read.IsError ? new PrPublicationState(Head: null, Holds: false) : new PrPublicationState(read.Value.Head, read.Value.Holds);
    }

    /// <summary>Reads until the head holds the fix, heartbeating.</summary>
    /// <param name="ask">The fix looked for.</param>
    /// <param name="heartbeat">Told before each read.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The head that holds it.</returns>
    public async Task<PrPublicationState> Await(PrPublication ask, Action heartbeat, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heartbeat);
        while (true)
        {
            heartbeat();
            var state = await Check(ask, cancellationToken).ConfigureAwait(false);
            if (state.Holds)
            {
                return state;
            }

            await Task.Delay(options.PublicationPoll, cancellationToken).ConfigureAwait(false);
        }
    }
}
