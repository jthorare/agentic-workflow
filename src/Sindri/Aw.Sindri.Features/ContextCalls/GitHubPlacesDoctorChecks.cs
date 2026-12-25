using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.ContextCalls;

/// <summary>'context:index-github-repos': a warning that names each repo of 'context.sources.github.repos' whose records are dropped because no profile repo matches it (issue 6441). No row when each has one.</summary>
/// <param name="approvals">The profile.</param>
/// <param name="engine">Checks the context settings.</param>
/// <param name="origins">Where each profile repo was cloned from; null places by name alone.</param>
internal sealed class GitHubPlacesDoctorChecks(IApprovedProfile approvals, IContextEngine engine, IRepoOrigins? origins) : IDoctorChecks
{
    internal const string Name = "context:index-github-repos";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var latest = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value is not { } loaded)
        {
            return [];
        }

        var repos = (loaded.Profile.Repos ?? []).ToList();
        var settings = engine.CheckSettings(loaded.Profile.Context, [.. repos.Select(static r => new ProfileRepoEntry(r.Name, r.Path))]);
        return settings.IsError || settings.Value.GitHub is not { } github
            ? []
            : Rows(github.Repos, repos.ToDictionary(static r => r.Name, r => origins?.Of(r.Path), StringComparer.OrdinalIgnoreCase));
    }

    internal static IReadOnlyList<DoctorCheck> Rows(IReadOnlyList<string> listed, IReadOnlyDictionary<string, PullRepo?> repos)
    {
        var placed = GitHubPlaces.Match(listed, repos);
        var lost = listed.Where(r => !placed.ContainsKey(r)).ToList();
        return lost.Count == 0
            ? []
            : [new DoctorCheck(Name, CheckState.Warn, $"no repo of the profile matches {string.Join(", ", lost)}, so its pull requests and issues are dropped",
                "sindri repo add <its clone>, or remove it from context.sources.github.repos")];
    }
}
