using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>What the pieces of the builder share: the request and the values resolved from it once.</summary>
internal sealed record PlanContext(
    SandboxRequest Request,
    string? WritablePath,
    ModelLoginSource Login,
    GithubCredentials Github,
    PlanLimits Limits,
    IReadOnlyList<PlanGroup> Groups,
    SandboxRepoSettings Repo)
{
    internal const string Always = "always blocked: ";

    internal bool WriteScope => WritablePath is not null;

    internal string Home => Request.Host.Home;

    internal string StateDir => Request.Host.StateDir;

    /// <summary>The folder of the live profile to bind, or null when there is no profile path or binding it would undo the home, state or Sindri-home masks (the folder is one of them or holds one).</summary>
    internal string? ProfileFolder
    {
        get
        {
            var host = Request.Host;
            var folder = host.ProfilePath is { Length: > 0 } path && path[0] == '/' ? path[..path.LastIndexOf('/')] : null;
            string[] masked = [host.Home, host.StateDir, host.SindriHome];
            return folder is { Length: > 0 } && !masked.Any(p => LinkedPaths.Within(p, folder) || LinkedPaths.Within(Real(p), Real(folder))) ? folder : null;

            string Real(string path) => host.RealPath?.Invoke(path) ?? path;   // why: the folder may be named by its real path while the home is named by a link to it
        }
    }

    /// <summary>The resolved toolkit directory to expose read-only via its skill/config/schemas/scripts/docs subfolders, or null when absent, unnormalized, or equal to / holding a masked root.</summary>
    internal string? ToolkitFolder
    {
        get
        {
            var host = Request.Host;
            var folder = host.ToolkitDir?.TrimEnd('/');
            if (folder is not { Length: > 1 } || folder[0] != '/' || folder.Contains("//", StringComparison.Ordinal)
                || folder.Split('/').Any(s => string.Equals(s, ".", StringComparison.Ordinal) || string.Equals(s, "..", StringComparison.Ordinal)))
            {
                return null;
            }

            string[] masked = [host.Home, host.StateDir, host.SindriHome];
            return masked.Any(p => p.StartsWith(folder + "/", StringComparison.Ordinal) || string.Equals(p, folder, StringComparison.Ordinal)) ? null : folder;
        }
    }

    internal string SessionHome => SessionHomePaths.For(Request.Host.SindriHome, Request.Launch);

    internal string RunArea => Request.Paths.RunArea;

    internal string? Worktree => Request.Paths.Worktree;

    /// <summary>The skill block's AW_DIR without its trailing slash: the one path the mounts bind read-write and the policy carves out; null for any other launch.</summary>
    internal string? SkillDirectory => Request.SkillEnvironment is { } skill && skill.TryGetValue("AW_DIR", out var awDir) && awDir.TrimEnd('/') is { Length: > 0 } directory ? directory : null;

    internal static PlanContext From(SandboxRequest request)
    {
        var settings = request.Settings;
        var repo = RepoDeclaration.For(settings, request.Repo);
        var writable = request.Attended ? request.Paths.Worktree : request.Policy!.WritablePath;   // why: Build checks a Step carries its policy
        var github = GithubCredentialResolver.For(request.Attended, settings, request.SkillPushes, request.Policy, request.GithubPushApproved);
        var limits = LimitsResolver.Resolve(new LimitsInput(
            settings?.Limits, settings?.Attended, request.Attended || (request.ByPerson && !request.KeepsStepTime), request.StepTimeout, request.LongMax, request.Host.TotalMemoryBytes, request.Host.CpuCores, request.ResourceLimits));
        var groups = HostGroups.Resolve(new GroupsInput(settings, repo, request.Target, writable is not null, request.Attended, github, request.OmitGroups) { AddGroups = request.AddGroups, McpHosts = request.McpHosts });
        return new PlanContext(request, writable, LoginSourceResolver.Resolve(settings, request.Target, request.Repo, request.Policy?.LoginSource), github, limits, groups, repo);
    }

    /// <summary>Every path the session can't see or read, in the order the mount stack denies them: permanent ones first, then the owner's.</summary>
    internal IReadOnlyList<DeniedPath> Denied()
    {
        var host = Request.Host;
        List<DeniedPath> denied =
        [
            new(StateDir, Always + "the ledger, profile, tokens and other runs' areas live here"),
        ];
        if (!string.Equals(host.SindriHome, StateDir, StringComparison.Ordinal))
        {
            denied.Add(new DeniedPath(host.SindriHome, Always + "Sindri's own state: the ledger, tokens and other runs' areas"));
        }

        denied.Add(new DeniedPath(SessionHomePaths.Sessions(host.SindriHome), Always + "other launches' session homes"));
        denied.Add(new DeniedPath("/var/run/docker.sock", Always + "the Docker socket is root on the host"));
        denied.Add(new DeniedPath("/run/podman", Always + "the Podman socket is root on the host"));
        denied.Add(new DeniedPath("/run/user/" + host.Uid.ToString(System.Globalization.CultureInfo.InvariantCulture), Always + "the ssh, gpg and dbus agent sockets sign as the owner"));
        denied.Add(new DeniedPath("/etc/ssh", Always + "host keys"));
        denied.Add(new DeniedPath("/root", Always + "not the session's"));
        denied.AddRange(host.OtherHomes.Select(h => new DeniedPath(h, Always + "other users' files")));
        if (host.IsMacOs)
        {
            denied.Add(new DeniedPath(Home + "/Library/Keychains", Always + "the owner's logins and keys"));

            // why: serve's TMPDIR (/private/var/folders/..../T) is per user and holds the ssh-agent and launchd sockets; the random part can only come from the host's environment
            if (host.Environment.TryGetValue("TMPDIR", out var hostTemp) && hostTemp.StartsWith('/') && hostTemp.TrimEnd('/').Length > 1)
            {
                denied.Add(new DeniedPath(hostTemp.TrimEnd('/'), Always + "the per-user temp directory holds the ssh-agent and launchd sockets"));
            }
        }

        return denied;
    }

    /// <summary>The owner's extra denies: the profile's 'sandbox.fs.denyExtra' and the line's capability policy. They are the last word in the stack.</summary>
    internal IReadOnlyList<DeniedPath> OwnerDenied() =>
    [
        .. (Request.Settings?.Fs?.DenyExtra ?? []).Select(p => new DeniedPath(p, "blocked by sandbox.fs.denyExtra in the profile")),
        .. (Request.ExtraDeny ?? []).Select(p => new DeniedPath(p, "blocked by the line's capability policy")),
    ];
}
