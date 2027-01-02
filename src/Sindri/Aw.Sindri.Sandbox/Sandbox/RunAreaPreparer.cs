using System.Text;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>
/// Makes the host side of a plan exist before bubblewrap starts (a bind needs its source): the per-launch and scratch directories, the empty global git config,
/// the pre-push hook (it refuses every push, or with agent-app lets scanned commits through to the run branch) and the plan file ('sandbox explain' reads it; SB-5a) and the dotnet, npm and npx shims.
/// </summary>
internal static partial class RunAreaPreparer
{
    private static readonly string _refusingPrePush = "#!/bin/sh\necho 'git push is not available in a sandboxed session: Sindri sends pushes and pull requests for you. " + SandboxStatusLine.Refusal + "' >&2\nexit 1\n";

    /// <summary>Gets where the run area is: the directory of the plan file that AW_SANDBOX_PLAN names.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The directory, or null when the plan names none.</returns>
    internal static string? RunAreaOf(SandboxPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return RunArea(plan);
    }

    /// <summary>
    /// Creates what the plan's required binds need and does not yet exist: scratch, spool and login directories, the run's ref directories and the read-write state the hooks share.
    /// The worktree and the run directory belong to the engine: a missing worktree is -015 and a missing run directory -016, never created here.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The refusal, or null when the run area is ready.</returns>
    internal static Error? Prepare(SandboxPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Worktree is { } worktree && !Directory.Exists(worktree))
        {
            return SandboxRefusal.For(SindriErrors.LaunchUnconfinable, SandboxReasons.WorktreeOutsideRepo, "the worktree does not exist: " + worktree);
        }

        if (!Directory.Exists(plan.RunDirectory))
        {
            return SandboxRefusal.For(SindriErrors.LaunchSelfCheckFailed, SandboxReasons.FsWrite, "the run directory does not exist: " + plan.RunDirectory);
        }

        var area = RunArea(plan);
        CreateMountPoints(plan);

        if (area is null)
        {
            return null;
        }

        var githubPush = plan.Github.EnablesPush();
        _ = Directory.CreateDirectory(area + "/shims");
        WriteShims(plan, area + "/shims");
        if (githubPush)
        {
            WriteGithubShims(plan, area + "/shims");
        }
        else
        {
            WriteReadOnlyGithubShims(plan, area + "/shims");
        }

        _ = Directory.CreateDirectory(area + "/githooks");
        // why: the hook depends on the plan (agent-app or profile-token allows the run branch and optional PR branch), so a re-prepare may flip modes and must not keep the other mode's hook.
        WriteIfDifferent(area + "/githooks/pre-push", githubPush ? SandboxShims.BranchOnlyPrePush(plan.RunNamespace, InstalledSindri(plan), plan.AllowedPushBranch) : _refusingPrePush);
        WriteIfAbsent(area + "/gitconfig.empty", string.Empty, executable: false);
        OwnerOnly.WriteAtomically(Path.Combine(area, LaunchPaths.PlanName), AwJson.Serialize(plan, SandboxFilesJson.Options));   // value-free: launcher-supplied variables carry no value; 'sandbox explain' reads this file
        return null;
    }

    private static void CreateMountPoints(SandboxPlan plan)
    {
        var engineOwned = new[] { plan.Worktree, plan.RunDirectory };
        foreach (var mount in plan.Mounts.Where(m => m is { Optional: false, Kind: PlanMountKind.ReadWrite or PlanMountKind.PerLaunchDir } && !engineOwned.Contains(m.Path, StringComparer.Ordinal)))
        {
            _ = Directory.CreateDirectory(mount.Source ?? mount.Path);
        }

        if (plan.Mechanism == SandboxMechanism.Seatbelt && RunArea(plan) is { } area)
        {
            OwnerOnly.EnsureDirectory(SandboxPaths.SeatbeltAgentFiles(area));   // there for the 'path-look' canary even when no file goes in it (Check again)
        }

        CreateTmpfsMountPoints(plan);
        CreateLinks(plan);
    }

    // why: bubblewrap can't create a mount point inside a read-only bind, so an optional tmpfs under a host directory that exists gets its directory made first (0700); under a missing one it stays skipped.
    private static void CreateTmpfsMountPoints(SandboxPlan plan)
    {
        foreach (var mount in plan.Mounts.Where(m => m is { Optional: true, Kind: PlanMountKind.Tmpfs } && Path.GetDirectoryName(m.Path) is { } parent && Directory.Exists(parent) && !Directory.Exists(m.Path)))
        {
            _ = OperatingSystem.IsWindows() ? Directory.CreateDirectory(mount.Path) : Directory.CreateDirectory(mount.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // why: Seatbelt plans express remapped HOME entries (home/.gemini -> login, home/.dotnet, home/.nuget/packages) and session-home links as PlanMountKind.Link; create them before self-check so the agent sees its staged login, hooks, skills, and toolchains.
    private static void CreateLinks(SandboxPlan plan)
    {
        foreach (var mount in plan.Mounts)
        {
            if (mount.Kind != PlanMountKind.Link || mount.Source is not { } target)
            {
                continue;
            }

            if (string.Equals(mount.Path, target, StringComparison.Ordinal) || (mount.Optional && !Path.Exists(target)))
            {
                continue;
            }

            if (Path.GetDirectoryName(mount.Path) is { Length: > 0 } parent)
            {
                _ = Directory.CreateDirectory(parent);
            }

            RemoveLinkSlot(mount.Path);
            _ = Directory.Exists(target) ? Directory.CreateSymbolicLink(mount.Path, target) : File.CreateSymbolicLink(mount.Path, target);
        }
    }

    private static void RemoveLinkSlot(string path)
    {
        var file = new FileInfo(path);
        if (file.LinkTarget is not null)
        {
            file.Delete();
            return;
        }

        var dir = new DirectoryInfo(path);
        if (dir.LinkTarget is not null)
        {
            dir.Delete();
            return;
        }

        if (file.Exists)
        {
            file.Delete();
        }
        else if (dir.Exists)
        {
            dir.Delete(recursive: true);
        }
    }

    // why: the stamp directory the planner binds at its own path, which bubblewrap and Seatbelt both show. Not a PATH lookup as for gh: serve's PATH may lack ~/.local/bin, and then every push would be refused;
    // and not 'current', which Seatbelt leaves as the host's link, so an install during the run would move it to a stamp the box can't read.
    private static string? InstalledSindri(SandboxPlan plan) =>
        plan.Mounts.FirstOrDefault(static m => m is { Kind: PlanMountKind.ReadOnly, Source: null } && Path.GetDirectoryName(m.Path) is { } parent && parent.EndsWith("/bin/cs", StringComparison.Ordinal) && !m.Path.EndsWith("/current", StringComparison.Ordinal)) is { } stamp
            ? stamp.Path + "/sindri"
            : null;

    private static string[] PathEntries(SandboxPlan plan) =>
        (plan.Environment.FirstOrDefault(e => string.Equals(e.Name, "PATH", StringComparison.Ordinal))?.Value ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);

    private static List<string> HostDirectories(SandboxPlan plan, string shimsDirectory)
    {
        var hostDirectories = PathEntries(plan).Where(e => !string.Equals(e, shimsDirectory, StringComparison.Ordinal) && !e.EndsWith("/bin-r1b", StringComparison.Ordinal)).ToList();
        if (plan.Environment.FirstOrDefault(e => string.Equals(e.Name, "DOTNET_ROOT", StringComparison.Ordinal))?.Value is { Length: > 0 } dotnetRoot)
        {
            hostDirectories.Add(dotnetRoot);
        }

        return hostDirectories;
    }

    // The planner's own bin-r1b entry, which the plan binds; a host PATH may carry another bin-r1b the box can't see.
    private static string? HeavyOf(string[] entries) =>
        entries.Length > 1 && entries[1].EndsWith("/bin-r1b", StringComparison.Ordinal) && ExecutableFiles.IsExecutable(entries[1] + "/heavy") ? entries[1] + "/heavy" : null;

    // The plan file sits in the run area, and AW_SANDBOX_PLAN names it.
    private static string? RunArea(SandboxPlan plan) =>
        plan.Environment.FirstOrDefault(e => string.Equals(e.Name, "AW_SANDBOX_PLAN", StringComparison.Ordinal))?.Value is { } file ? Path.GetDirectoryName(file) : null;

    private static void WriteIfDifferent(string path, string content)
    {
        if (File.Exists(path) && string.Equals(File.ReadAllText(path), content, StringComparison.Ordinal))
        {
            return;
        }

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        WriteIfAbsent(path, content, executable: true);
    }

    private static void WriteIfAbsent(string path, string content, bool executable)
    {
        if (File.Exists(path))
        {
            return;
        }

        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | (executable ? UnixFileMode.UserExecute : UnixFileMode.None);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, mode);
        }
    }
}
