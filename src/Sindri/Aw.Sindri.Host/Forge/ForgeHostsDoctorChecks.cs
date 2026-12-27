using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Forge;

/// <summary>
/// 'forge:hosts': a warning that names each profile repo whose origin host is not in 'workflow.forge.hosts', so Sindri reads no pull request there (issue 6849).
/// No row when each host is listed, when a repo has no origin, or when the profile names no 'workflow.forge.adapter'.
/// </summary>
/// <param name="approvals">The profile.</param>
/// <param name="origins">Where each profile repo was cloned from.</param>
internal sealed class ForgeHostsDoctorChecks(IApprovedProfile approvals, IRepoOrigins origins) : IDoctorChecks
{
    internal const string Name = "forge:hosts";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var latest = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value?.Profile is not { Workflow.Forge: { Adapter: { } adapter } forge } profile)
        {
            return [];   // the 'profile' and 'forge:credential' rows say a profile that can't be read
        }

        var hosts = forge.Hosts ?? [];
        var skipped = new List<(string Name, string Host)>();
        foreach (var repo in profile.Repos ?? [])
        {
            if (origins.Of(repo.Path) is { } origin && !hosts.Contains(origin.Host, StringComparer.OrdinalIgnoreCase))
            {
                skipped.Add((repo.Name, origin.Host));
            }
        }

        return skipped.Count == 0 ? [] : [Row(adapter, hosts.Count, skipped)];
    }

    private static DoctorCheck Row(string adapter, int listed, List<(string Name, string Host)> skipped)
    {
        string[] missing = [.. skipped.Select(static r => r.Host).Distinct(StringComparer.OrdinalIgnoreCase)];
        // why: the github adapter refuses a second host (ForgeAdapters), so there "add it" would stop every pull request read
        var fix = string.Equals(adapter, "github", StringComparison.Ordinal) && listed + missing.Length > 1
            ? "the github adapter takes one host: set workflow.forge.hosts in profile.yaml to the host of the repos Sindri should read"
            : $"add {string.Join(", ", missing)} to workflow.forge.hosts in profile.yaml";
        return new DoctorCheck(Name, CheckState.Warn, $"workflow.forge.hosts does not list the host of {string.Join(", ", skipped.Select(static r => $"{r.Name} ({r.Host})"))}, so Sindri reads no pull requests there", fix);
    }
}
