using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.Launches;

/// <summary>The checkouts of the approved profile's repos, and the sessions' directories in the same form, so a row can say where one lies from the other (issue 6551).</summary>
/// <param name="approvals">The profile that names the checkouts.</param>
/// <param name="locator">Resolves a path.</param>
public sealed class SessionCheckouts(IApprovedProfile approvals, IRepoLocator locator)
{
    /// <summary>Each repo's checkout path by the repo's name; empty when no profile is approved.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The paths, resolved.</returns>
    public async ValueTask<IReadOnlyDictionary<string, string>> Paths(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        return approved.IsSuccess && approved.Value is { } loaded
            ? (loaded.Profile.Repos ?? []).GroupBy(static r => r.Name, StringComparer.Ordinal).ToDictionary(static g => g.Key, g => locator.Real(g.First().Path), StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary><paramref name="session"/> with its directory in the form <see cref="Paths"/> gives.</summary>
    /// <param name="session">The session as observed.</param>
    /// <returns>The session with its directory resolved.</returns>
    public ObservedSession Resolved(ObservedSession session) =>
        session.Cwd is { } cwd ? session with { Cwd = locator.Real(cwd) } : session;
}
