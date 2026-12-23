using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// What the publication activities do (SND-REVIEW-HEAD): an address-review session ending says nothing about the PR, so the node is done only once the PR's head holds its fix. A push that is still on
/// its way, was refused or failed looks the same here (the head lacks the change), and so does somebody else's push. It only reads, so a restarted worker just reads again.
/// </summary>
/// <param name="heads">Reads the PR head.</param>
/// <param name="options">How often to read it.</param>
/// <param name="clock">Says when the wait is over.</param>
/// <param name="repos">Names the checkout's forge repo; null without a forge.</param>
/// <param name="pulls">Says whether the PR is still open; null without a forge.</param>
internal sealed class SkillPublicationWatching(IPrHead heads, AgentRuntimeOptions options, TimeProvider clock, IForgeRepos? repos, IPullRequests? pulls)
{
    /// <summary>Reads once.</summary>
    /// <param name="ask">The fix looked for.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The head, whether it holds the fix and whether the PR is closed; a head of null when origin couldn't be read.</returns>
    public async Task<PrPublicationState> Check(PrPublication ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var read = await heads.Read(ask.RepoPath, ask.Number, ask.Commit, cancellationToken).ConfigureAwait(false);
        var state = read.IsError ? new PrPublicationState(Head: null, Holds: false) : new PrPublicationState(read.Value.Head, read.Value.Holds);
        return state.Holds ? state : state with { Closed = await Closed(ask, cancellationToken).ConfigureAwait(false) };
    }

    /// <summary>Reads until there is nothing left to wait for, or until the ask gives up, heartbeating.</summary>
    /// <param name="ask">The fix looked for.</param>
    /// <param name="heartbeat">Told before each read.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The last read.</returns>
    public async Task<PrPublicationState> Await(PrPublication ask, Action heartbeat, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(heartbeat);
        while (true)
        {
            heartbeat();
            var state = await Check(ask, cancellationToken).ConfigureAwait(false);
            if (PrPublication.SettledBy(state) || clock.GetUtcNow() >= ask.Until)
            {
                return state;
            }

            await Task.Delay(options.PublicationPoll, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    // False whenever the forge can't say: the wait then ends by the fix arriving or by its cap.
    private async Task<bool> Closed(PrPublication ask, CancellationToken cancellationToken)
    {
        if (repos is null || pulls is null)
        {
            return false;
        }

        var repo = await repos.OfWorkspace(ask.RepoPath, cancellationToken).ConfigureAwait(false);
        if (repo.IsError || PrReference.PullLink(ask.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), repo.Value.Host, repo.Value.Owner, repo.Value.Name) is not { } link)
        {
            return false;
        }

        var view = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        return view.IsSuccess && view.Value.State != PullState.Open;
    }
}
