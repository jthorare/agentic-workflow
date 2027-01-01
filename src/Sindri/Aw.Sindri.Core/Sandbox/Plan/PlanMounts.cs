using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>Builds the mount stack, bottom to top (sandbox spec §3.1): the root, an empty home, the allowlist, the agent home, the denies, the hook inventory, the writable set, the owner's last word.</summary>
internal static class PlanMounts
{
    private const long MaskBytes = 1024 * 1024;
    private static readonly string[] _toolkitSubdirs = ["skills", "config", "schemas", "scripts", "docs"];

    private static readonly PlanMount[] _homeDefaults =
    [
        new(".dotnet", PlanMountKind.ReadOnly, Reason: "the .NET SDK"),
        new(".dotnet/corefx", PlanMountKind.Tmpfs, Size: CorefxTmpfsBytes, Reason: "the .NET runtime's lock files; private to the run", PrivateScratch: true),   // why: the runtime mkdirs corefx/Runtime (0700) for its named mutexes, and .dotnet is read-only
        new(".cargo", PlanMountKind.ReadOnly, Reason: "Rust tools"),
        new(".rustup", PlanMountKind.ReadOnly, Reason: "Rust toolchains"),
        new(".local/bin", PlanMountKind.ReadOnly, Reason: "tools, and the sindri and judge wrappers"),
        new(".nuget/packages", PlanMountKind.ReadWrite, Reason: "a restore writes new packages; shared with the owner's builds"),
        new(".npm/_cacache", PlanMountKind.ReadWrite, Reason: "the npm cache; shared with the owner's builds"),
    ];

    private const long RunTmpfsBytes = 16L * 1024 * 1024;
    private const long CorefxTmpfsBytes = 4L * 1024 * 1024;

    internal static IReadOnlyList<PlanMount> Build(PlanContext c)
    {
        List<PlanMount> m =
        [
            new("/", PlanMountKind.ReadOnly, Reason: "the system, toolchains and other repos can be read, not written"),
            new("/dev", PlanMountKind.Dev, Reason: "a fresh /dev"),
            new("/proc", PlanMountKind.Proc, Reason: "a fresh /proc"),
            new("/run", PlanMountKind.Tmpfs, Size: RunTmpfsBytes, Reason: "an empty /run: the user sockets and the Docker socket are gone, and the net directory has a place to bind"),
            new("/tmp", PlanMountKind.ReadWrite, c.RunArea + "/tmp", Reason: "private scratch, removed with the run"),
            new(c.Home, PlanMountKind.Tmpfs, Size: c.Limits.HomeTmpfsBytes, Reason: "an empty home: only the entries below exist"),
        ];
        AddHomeAllow(m, c);
        AddAgentBinary(m, c);
        AddLogin(m, c, inSindriHome: false);
        AddMasks(m, c);
        m.AddRange(c.Denied().Select(d => new PlanMount(d.Path, PlanMountKind.Deny, Reason: d.Reason)));
        AddInventory(m, c);
        AddLogin(m, c, inSindriHome: true);   // why: a separate-login agent home lives in Sindri's home, which AddInventory just emptied; it goes on top of the mask
        AddLaunchFiles(m, c);
        AddSkillState(m, c);
        AddResourceState(m, c);
        AddAttachments(m, c);
        AddWritable(m, c);
        m.AddRange(c.OwnerDenied().Select(d => new PlanMount(d.Path, PlanMountKind.Deny, Reason: d.Reason)));
        return m;
    }

    private static void AddHomeAllow(List<PlanMount> m, PlanContext c)
    {
        m.AddRange(_homeDefaults.Select(d => d with { Path = $"{c.Home}/{d.Path}", Optional = true }));
        var playwright = c.Request.Host.IsMacOs ? "Library/Caches/ms-playwright" : ".cache/ms-playwright";
        m.Add(new PlanMount($"{c.Home}/{playwright}", PlanMountKind.ReadOnly, Reason: "Playwright browsers for ui-evidence", Optional: true));
        IEnumerable<HomeAllowEntry> declared = [.. c.Request.Settings?.Fs?.HomeAllow ?? [], .. c.Repo.HomeAllow ?? []];
        m.AddRange(declared.Select(e => new PlanMount($"{c.Home}/{e.Path}", e.Mode == MountMode.ReadWrite ? PlanMountKind.ReadWrite : PlanMountKind.ReadOnly, Reason: "allowed by the profile", Optional: true)));
        m.AddRange((c.Repo.CachePaths ?? []).Select(p => new PlanMount($"{c.Home}/{p}", PlanMountKind.ReadWrite, Reason: "a cache path this repo declares", Optional: true)));
    }

    // #2149: a link in ~/.local/bin into another home folder dangles in the empty home unless that folder is bound too.
    private static void AddAgentBinary(List<PlanMount> m, PlanContext c)
    {
        foreach (var (link, real) in AgentBinaryTree.Links(c))
        {
            if (!m.Exists(x => Covers(x, real, c.Home)))
            {
                m.Add(new PlanMount(AgentBinaryTree.Of(c.Home, real), PlanMountKind.ReadOnly, Reason: $"the agent binary's install tree: {link} links into it"));
            }
        }
    }

    private static void AddLogin(List<PlanMount> m, PlanContext c, bool inSindriHome)
    {
        if (c.Request.Login is not { } login)
        {
            return;
        }

        foreach (var mount in login.Mounts.Where(x => InSindriHome(c, x.SandboxPath) == inSindriHome))
        {
            var kind = mount.Mode == MountMode.ReadWrite ? PlanMountKind.ReadWrite : PlanMountKind.ReadOnly;
            m.Add(new PlanMount(mount.SandboxPath, kind, string.Equals(mount.HostPath, mount.SandboxPath, StringComparison.Ordinal) ? null : mount.HostPath, Reason: $"the agent home, from the {SandboxWire.Name(c.Login)} login source"));
        }

        if (!inSindriHome && login.Source == ModelLoginSource.OwnerCopy)
        {
            AddTranscripts(m, c, login);   // why: a separate login keeps its transcripts in its own agent home, bound whole
        }
    }

    private static bool InSindriHome(PlanContext c, string path) => path.StartsWith(c.Request.Host.SindriHome + "/", StringComparison.Ordinal);

    // The CLI writes under its config directory, which is a per-launch copy; only this worktree's transcripts go back to the owner's real 'projects/<key>', so
    // Sindri's readers and a resume find them. The memory directory inside stays the owner's (spec §3.1).
    private static void AddTranscripts(List<PlanMount> m, PlanContext c, PreparedLogin login)
    {
        if (c.Worktree is not { } worktree || !login.Environment.TryGetValue("CLAUDE_CONFIG_DIR", out var config))
        {
            return;
        }

        var key = ProjectKey.For(worktree);
        var real = $"{c.Home}/.claude/projects/{key}";
        m.Add(new PlanMount($"{config}/projects/{key}", PlanMountKind.ReadWrite, real, Reason: "this worktree's transcripts, in the owner's agent home"));
        m.Add(new PlanMount($"{config}/projects/{key}/memory", PlanMountKind.ReadOnly, real + "/memory", Reason: "the owner's memory for this project stays read-only", Optional: true));
    }

    private static void AddMasks(List<PlanMount> m, PlanContext c)
    {
        foreach (var path in new[] { c.Home + "/.claude/.credentials.json", c.Home + "/.codex/auth.json" })
        {
            if (m.Exists(x => Covers(x, path, c.Home)))
            {
                m.Add(new PlanMount(path, PlanMountKind.Deny, Reason: PlanContext.Always + "the owner's own login file; a session gets its login from its credential source"));
            }
        }
    }

    // The owner's real home is what is bound at its own path (no other host source); the root and the empty home don't count.
    private static bool Covers(PlanMount mount, string path, string home) =>
        mount.Kind is PlanMountKind.ReadOnly or PlanMountKind.ReadWrite
        && mount.Source is null
        && mount.Path.StartsWith(home + "/", StringComparison.Ordinal)
        && (string.Equals(mount.Path, path, StringComparison.Ordinal) || path.StartsWith(mount.Path + "/", StringComparison.Ordinal));

    private static void AddInventory(List<PlanMount> m, PlanContext c)
    {
        foreach (var entry in HookInventory.StatePaths.Where(e => e.Kind != StatePathKind.Absent))
        {
            m.Add(Inventory($"{c.StateDir}/{entry.Path}", entry, $"{c.RunArea}/spool/{entry.Path}"));
        }

        AddBinaries(m, c);
        AddSindriHome(m, c);
    }

    // The state directory is otherwise absent, so the wrappers in ~/.local/bin would fail at exec without the stamp; 'current' is a sibling link the sandbox does not have.
    private static void AddBinaries(List<PlanMount> m, PlanContext c)
    {
        if (c.Request.Host.CsBinDir.Length > 0)
        {
            m.Add(new PlanMount(c.Request.Host.CsBinDir, PlanMountKind.ReadOnly, Reason: "the installed C# sindri, judge and aw-hook"));
            m.Add(new PlanMount(c.StateDir + "/bin/cs/current", PlanMountKind.ReadOnly, c.Request.Host.CsBinDir, Reason: "the wrappers exec into 'current': resolved to the stamp at plan time"));
        }

        // why: pinned host tool binaries (temporal, temporal-test-server, tla2tools, vale) live under $AW_STATE_DIR/cache/bin;
        // mounting them read-only lets local fixture/dev-server runs (ui-evidence, sindri-prove.sh) start Temporal without exposing other cache dirs.
        m.Add(new PlanMount(c.StateDir + "/cache/bin", PlanMountKind.ReadOnly, Reason: "pinned host binaries (temporal, tla2tools, vale)", Optional: true) { ResolveRealPath = true });

        var dotnet = c.Request.Host.Environment.TryGetValue("DOTNET_ROOT", out var root) ? root : string.Empty;
        if (dotnet.Length > 0 && !string.Equals(dotnet, c.Home + "/.dotnet", StringComparison.Ordinal))
        {
            m.Add(new PlanMount(dotnet, PlanMountKind.ReadOnly, Reason: "DOTNET_ROOT, the native binaries' runtime"));
        }
    }

    // Rev 7: the real home and the other launches' session homes are masked so the mountpoints exist, then only what the session home's links need is bound, shallow to deep.
    private static void AddSindriHome(List<PlanMount> m, PlanContext c)
    {
        var home = c.Request.Host.SindriHome;
        var session = c.SessionHome;
        m.Add(new PlanMount(home, PlanMountKind.Tmpfs, Size: MaskBytes, Reason: "Sindri's real home is empty here: only the entries below exist"));
        m.Add(new PlanMount(SessionHomePaths.Sessions(home), PlanMountKind.Tmpfs, Size: MaskBytes, Reason: "other launches' session homes are absent"));
        m.Add(new PlanMount(home + "/launches", PlanMountKind.ReadWrite, Reason: "the session home's launches link resolves here; session-id-report and the turn-ended marker write to it"));
        if (c.ProfileFolder is { } profile)
        {
            m.Add(new PlanMount(profile, PlanMountKind.ReadOnly, Reason: "the live profile's folder, read-only and bound as a folder so a save's rename is seen: the CLI's in-process profile reads"));
        }

        m.Add(new PlanMount(session, PlanMountKind.ReadOnly, Reason: "this launch's session home: the Step's policy file and MCP config; the agent can't rewrite its own policy"));
        m.Add(new PlanMount(session + "/control.json", PlanMountKind.ReadOnly, Reason: "written by the launcher: the endpoint record with the forwarder's URL"));
        m.Add(new PlanMount(session + "/gh-config", PlanMountKind.ReadWrite, Reason: "the GitHub CLI's empty config directory, so gh finds no login"));
        if (c.Github.EnablesPush())
        {
            m.Add(new PlanMount(SessionHomePaths.GhTokenDirectory(session), PlanMountKind.ReadOnly, Reason: "the agent GitHub token's folder, bound as a directory so a refresh's rename is seen (R1-14)"));
        }
    }

    private static PlanMount Inventory(string path, StatePathEntry entry, string spool)
    {
        if (entry.Kind == StatePathKind.PerLaunchDir)
        {
            return new PlanMount(path, PlanMountKind.PerLaunchDir, spool, Reason: entry.UsedBy);
        }

        return new PlanMount(path, entry.Kind == StatePathKind.ReadOnly ? PlanMountKind.ReadOnly : PlanMountKind.ReadWrite, Reason: entry.UsedBy, Optional: entry.Kind == StatePathKind.ReadOnly);   // a read-write state directory is made, never skipped: a session with a private locks/ or judge/ shares nothing with the box
    }

    private static void AddLaunchFiles(List<PlanMount> m, PlanContext c)
    {
        m.Add(new PlanMount("/run/sindri/net", PlanMountKind.ReadOnly, c.Request.Net.NetDir, Reason: "the sockets to Sindri and the egress proxy"));
        m.Add(new PlanMount(c.RunArea + "/shims", PlanMountKind.ReadOnly, Reason: "the dotnet, npm and npx shims that go through heavy"));
        m.Add(new PlanMount(c.RunArea + "/githooks", PlanMountKind.ReadOnly, Reason: "the refusing pre-push and the repo's own hooks"));
        m.Add(new PlanMount(c.RunArea + "/gitconfig.empty", PlanMountKind.ReadOnly, Reason: "an empty global git config"));
        m.Add(new PlanMount(c.RunArea + "/sandbox-plan.json", PlanMountKind.ReadOnly, Reason: "the value-free summary 'sandbox explain' reads"));
    }

    // A skill's state folders (SkillLaunchEnv.StateFoldersOf, the list its result paths are checked against) are made, never skipped.
    private static void AddSkillState(List<PlanMount> m, PlanContext c)
    {
        if (c.ToolkitFolder is { } toolkit)
        {
            foreach (var sub in _toolkitSubdirs)
            {
                Beneath(m, new PlanMount($"{toolkit}/{sub}", PlanMountKind.ReadOnly, Reason: "the toolkit checkout ($AW_TOOLKIT), read-only for skill scripts and preambles", Optional: true) { ResolveRealPath = true });
            }
        }

        if (c.Request.SkillTrialDirectory is { } trial)
        {
            Beneath(m, new PlanMount(trial.TrimEnd('/'), PlanMountKind.ReadOnly, Reason: "the trial's --skills folder"));   // why: the home is an empty tmpfs, so a folder under it is invisible until it is mounted
        }

        if (c.SkillDirectory is not { } directory)
        {
            return;
        }

        foreach (var (path, reason) in SkillLaunchEnv.StateFoldersOf(directory, c.StateDir))
        {
            Beneath(m, new PlanMount(path, PlanMountKind.ReadWrite, Reason: reason));
        }
    }

    // PR 14: the owner's resource folder, read-write at its own path. Like the skill folders it goes above the masks over its parent (a resource lives under Sindri's home).
    private static void AddResourceState(List<PlanMount> m, PlanContext c)
    {
        foreach (var resource in c.Request.ResourceMounts ?? [])
        {
            Beneath(m, new PlanMount(resource.HostPath.TrimEnd('/'), PlanMountKind.State, Reason: $"the {resource.Name} folder of this run's owner"));
        }
    }

    // Like the resource folders it goes above the mask over Sindri's home, so this one folder shows and every other owner's stays hidden.
    private static void AddAttachments(List<PlanMount> m, PlanContext c)
    {
        if (c.Request.Attachments is { } folder)
        {
            Beneath(m, new PlanMount(folder.TrimEnd('/'), PlanMountKind.ReadOnly, Reason: "the files a person gave this agent", Optional: true));
        }
    }

    // A later mount wins, so a bind appended last would bring back whatever an earlier mask or deny hides inside it (a Sindri home under AW_DIR, found in F-1's
    // hand test). It goes above the last mount over it and below the first one inside it.
    private static void Beneath(List<PlanMount> m, PlanMount mount)
    {
        var above = m.FindLastIndex(x => string.Equals(x.Path, "/", StringComparison.Ordinal) || string.Equals(x.Path, mount.Path, StringComparison.Ordinal) || mount.Path.StartsWith(x.Path + "/", StringComparison.Ordinal)) + 1;
        var inside = m.FindIndex(above, x => x.Path.StartsWith(mount.Path + "/", StringComparison.Ordinal));
        m.Insert(inside < 0 ? m.Count : inside, mount);
    }

    private static void AddWritable(List<PlanMount> m, PlanContext c)
    {
        var paths = c.Request.Paths;
        m.Add(new PlanMount(paths.RunDirectory, PlanMountKind.ReadWrite, Reason: "the Step's outputs"));
        m.Add(new PlanMount(paths.GitCommonDir, PlanMountKind.ReadOnly, Reason: "the git directory: config, hooks, packed-refs, tags and other runs' refs stay read-only"));   // why: PlanChecks proved it is a clean path inside the repo
        if (paths.Worktree is { } nestedWt && nestedWt.StartsWith(paths.Repo + "/", StringComparison.Ordinal))
        {
            // why: when a worktree sits inside the main repo (e.g. <repo>/.claude/worktrees/...), Codex walks up from cwd to read <repo>/.codex/config.toml and fails with EPERM if ancestor metadata is visible but .codex is denied
            m.Add(new PlanMount(paths.Repo + "/.codex", PlanMountKind.ReadOnly, Reason: "the repo's project .codex config, read-only for nested worktrees", Optional: true));
        }

        if (c.WritablePath is not { } worktree)
        {
            if (paths.Worktree is { } readOnly)
            {
                m.Add(new PlanMount(readOnly, PlanMountKind.ReadOnly, Reason: "the run's worktree, read-only for a read-only Step (the agent starts in it)"));
            }

            return;
        }

        m.Add(new PlanMount(worktree, PlanMountKind.ReadWrite, Reason: "the run's worktree"));
        if (paths.Facts.IsStandaloneClone)
        {
            // why: a standalone clone keeps its git metadata inside the worktree; bound read-only over the read-write tree (after it, so it wins), it can't be written, renamed or swapped, and the host commits for the session
            m.Add(new PlanMount(worktree + "/.git", PlanMountKind.ReadOnly, Reason: "the clone's own git metadata, read-only: the host commits for the session"));
            return;
        }

        var git = paths.GitCommonDir;
        var ns = c.Request.RunNamespace;
        m.Add(new PlanMount(git + "/objects", PlanMountKind.ReadWrite, Reason: "a commit writes objects"));
        m.Add(new PlanMount($"{git}/worktrees/{paths.Facts.GitdirName ?? worktree[(worktree.LastIndexOf('/') + 1)..]}", PlanMountKind.ReadWrite, Reason: "the worktree's own git state"));   // why: git names the folder at 'worktree add' time; a renamed or clashing folder gets another name, which the '.git' file's gitdir line holds
        m.Add(new PlanMount($"{git}/refs/heads/{ns}", PlanMountKind.ReadWrite, Reason: "the run's ref directory: the branch lives one level inside it"));
        m.Add(new PlanMount($"{git}/logs/refs/heads/{ns}", PlanMountKind.ReadWrite, Reason: "the run's reflog directory"));
    }
}
