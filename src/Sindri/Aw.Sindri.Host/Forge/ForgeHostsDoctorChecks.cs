using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Forge;

/// <summary>
/// 'forge:hosts': a warning that names each profile repo whose origin host the forge does not list, so Sindri reads no pull request there (issues 6849, 6876).
/// No row when each host is listed, when a repo has no origin, or when there is no forge: no 'workflow.forge.adapter' and no connected GitHub.
/// </summary>
/// <param name="approvals">The profile.</param>
/// <param name="forges">The effective forge configuration.</param>
/// <param name="origins">Where each profile repo was cloned from.</param>
internal sealed class ForgeHostsDoctorChecks(IApprovedProfile approvals, EffectiveForge forges, IRepoOrigins origins) : IDoctorChecks
{
    internal const string Name = "forge:hosts";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var latest = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        var current = await forges.Current(cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value?.Profile is not { } profile || current.IsError || current.Value is not { } forge || EffectiveForge.IsConnectedGitHub(forge))
        {
            return [];   // the 'profile' and 'forge:credential' rows say a profile or connection that can't be read
        }

        var skipped = Skipped(profile, forge);
        if (skipped.Count == 0)
        {
            return [];
        }

        var (detail, fix) = ForgeSkips.Words(forge, skipped);
        return [new DoctorCheck(Name, CheckState.Warn, detail, fix)];
    }

    private List<(string Name, string Host)> Skipped(SindriProfile profile, ForgeSettings forge)
    {
        var skipped = new List<(string Name, string Host)>();
        foreach (var repo in profile.Repos ?? [])
        {
            if (ForgeSkips.Of(forge, repo.Path, origins) is { } origin)
            {
                skipped.Add((repo.Name, origin.Host));
            }
        }

        return skipped;
    }
}
