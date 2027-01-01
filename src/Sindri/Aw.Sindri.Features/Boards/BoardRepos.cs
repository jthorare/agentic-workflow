using Aw.Kernel;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.Boards;

/// <summary>The repos of the live profile with the 'owner/name' of each checkout's origin (issue 5044): what a board's open-PR radar is keyed by. Git is asked once per checkout (<see cref="DefaultBoardsSeen"/>).</summary>
/// <param name="approvals">The live profile's repos.</param>
/// <param name="tree">Reads a checkout's origin.</param>
/// <param name="clock">The read time.</param>
/// <param name="seen">The origins this process read already.</param>
/// <param name="picker">The agent a card gets when nothing was chosen.</param>
internal sealed class BoardRepos(IApprovedProfile approvals, IRepoScanTree tree, TimeProvider clock, DefaultBoardsSeen seen, AgentPicker? picker = null)
{
    /// <summary>The agent a card gets when nothing was chosen; null only in a test that starts no column skill.</summary>
    internal AgentPicker? Picker { get; } = picker;

    /// <summary>The live profile source behind these repos.</summary>
    internal IApprovedProfile Profiles { get; } = approvals;

    /// <summary>Reads the profile's repos. Degrades an invalid profile to empty when <paramref name="forRead"/> is set (#3435); otherwise fails closed.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <param name="forRead">True for read surfaces that tolerate an invalid profile; false to fail closed.</param>
    /// <returns>Each repo with its 'owner/name', null for a checkout with no usable origin; none without a profile; or the profile's error.</returns>
    public async ValueTask<Result<IReadOnlyList<(RepoEntry Checkout, string? Repo)>>> Read(CancellationToken cancellationToken, bool forRead = true)
    {
        var profile = forRead
            ? await Profiles.ForRead(cancellationToken).ConfigureAwait(false)
            : await Profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        var read = new List<(RepoEntry Checkout, string? Repo)>();
        foreach (var checkout in profile.Value?.Profile.Repos ?? [])
        {
            read.Add((checkout, await Of(checkout.Path, cancellationToken).ConfigureAwait(false)));
        }

        return Results.Success<IReadOnlyList<(RepoEntry Checkout, string? Repo)>>(read);
    }

    /// <summary>The 'owner/name' of one checkout's origin.</summary>
    /// <param name="checkout">A main checkout's path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>'owner/name', or null when it has no usable origin.</returns>
    public async ValueTask<string?> Of(string checkout, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (seen.Knows(checkout, now, out var repo))
        {
            return repo;
        }

        repo = RepoScanRules.Origin(await tree.Origin(checkout, cancellationToken).ConfigureAwait(false))?.Slug;
        seen.Learn(checkout, repo, now);
        return repo;
    }
}
