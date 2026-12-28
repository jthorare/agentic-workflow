using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// The Seatbelt form of a plan (sandbox spec §3.1, SB-9): Seatbelt has no bind mounts, no tmpfs and no network namespace, so it can only allow or deny REAL paths.
/// Every remapped entry names its host path, the empty home becomes a per-launch folder of links, and what a bind would have hidden is denied, with the allowed entries after the deny that covers them (the last matching rule wins).
/// </summary>
internal static partial class SeatbeltPlan
{
    internal static SandboxPlan Rewrite(SandboxPlan plan, PlanContext c)
    {
        var rewriter = new Rewriter(c);
        var mounts = rewriter.Mounts(plan.Mounts);
        var allowLoopback = string.Equals(c.Request.Target.Value, "antigravity", StringComparison.Ordinal);
        return plan with
        {
            Mounts = mounts,
            // why: Antigravity starts an embedded language server on 127.0.0.1:0 even with --no-server; macOS has no network namespace, so Seatbelt opens localhost TCP only for antigravity while external egress stays locked to the proxy
            Network = allowLoopback ? plan.Network with { AllowLoopback = true, RemotePort = c.Request.Net.RemotePort } : plan.Network,
            Environment = rewriter.Environment(plan.Environment),
            Inner = InnerSandbox.Off,   // why: the agent CLIs run Seatbelt themselves on macOS and a profile nested in a profile is expected to fail; to be proven on a Mac before this changes
        };
    }

    // An unusual place for Sindri's home.
    [GeneratedRegex("^(/system/volumes/data)?(/private)?/tmp/(msbuild[^/]*|[0-9a-f]+)(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnusualPlace { get; }

    /// <summary>An unusual place for Sindri's home, the state folder or the owner's home is refused.</summary>
    /// <param name="unrewritten">The plan before <see cref="Rewrite"/>.</param>
    /// <param name="c">The plan's context.</param>
    /// <returns>SND-LAUNCH-015 for such a place, else null.</returns>
    internal static Error? Places(SandboxPlan unrewritten, PlanContext c)
    {
        var host = c.Request.Host;
        string[] own = [host.Home, host.StateDir, host.SindriHome, c.RunArea];
        var sindris = own[1..];
        var moved = unrewritten.Mounts.Where(m => m.Source is not null && !string.Equals(m.Path, "/tmp", StringComparison.Ordinal)).Select(m => m.Path);
        var unusual = own.Any(UnusualPlace.IsMatch)
            || sindris.Any(p => moved.Any(folder => Under(p, folder)) || (c.Worktree is { } worktree && Under(p, worktree)));
        return unusual
            ? SandboxRefusal.For(SindriErrors.LaunchUnconfinable, SandboxReasons.WorktreeOutsideRepo, "the sandbox can't protect this place: choose another place for Sindri's home and state folder (AW_SINDRI_HOME, AW_STATE_DIR)")
            : null;
    }

    /// <summary>The rule for a Seatbelt plan: a link sits inside the run area, the launch's own session home (where control.json is linked), or this launch's staged OwnerCopy login directory, and never on its own target, because the run-area preparer replaces whatever is at a link's path.</summary>
    /// <param name="plan">The rewritten plan.</param>
    /// <param name="runArea">The launch's run area.</param>
    /// <param name="sessionHome">The launch's session home.</param>
    /// <param name="stagedLogin">This launch's staged OwnerCopy login directory, or null when no per-launch staged login directory is used.</param>
    /// <returns>SND-LAUNCH-016 when a link breaks the rule, else null.</returns>
    internal static Error? Check(SandboxPlan plan, string runArea, string sessionHome, string? stagedLogin = null)
    {
        var bad = plan.Mounts.FirstOrDefault(m =>
            m.Kind == PlanMountKind.Link
            && (string.Equals(m.Path, m.Source, StringComparison.Ordinal)
                || !(Under(m.Path, runArea)
                    || Under(m.Path, sessionHome)
                    || (stagedLogin is { Length: > 0 } && Under(m.Path, stagedLogin)))));
        if (bad is not null)
        {
            return SandboxRefusal.For(SindriErrors.LaunchSelfCheckFailed, SandboxReasons.FsDeny, $"the link '{bad.Path}' would replace a path outside the run area and the session home or point at itself");
        }

        // why: the launcher writes the agent's files beside the plan file, and the profile protects the run area's folder: both must be one place
        var planFile = plan.Environment.FirstOrDefault(e => string.Equals(e.Name, SandboxEnvironment.Plan, StringComparison.Ordinal))?.Value;
        return planFile is null || string.Equals(planFile, runArea + "/sandbox-plan.json", StringComparison.Ordinal)
            ? null
            : SandboxRefusal.For(SindriErrors.LaunchSelfCheckFailed, SandboxReasons.FsDeny, "the agent's files would not be written to the folder the sandbox protects");
    }

    private static bool Under(string path, string directory) =>
        string.Equals(path, directory, StringComparison.Ordinal) || path.StartsWith(directory.TrimEnd('/') + "/", StringComparison.Ordinal);

    private sealed class Rewriter(PlanContext c)
    {
        private readonly List<(string From, string To)> _rebase = [];
        private readonly List<PlanMount> _out = [];
        private readonly HashSet<PlanMount> _moved = new(ReferenceEqualityComparer.Instance);   // real paths that may sit inside a directory the stack denies later: they go back after that deny
        private readonly string _homeDir = c.RunArea + "/home";
        private readonly string _current = c.StateDir + "/bin/cs/current";
        private readonly string _control = c.SessionHome + "/control.json";
        private readonly List<string> _linked = [];   // the inside paths a link already stands for: anything below one reaches the owner's folder through it
        private int _homeStart;
        private int _homeEnd;

        internal List<PlanMount> Mounts(IReadOnlyList<PlanMount> all)
        {
            var ownerCount = c.OwnerDenied().Count;
            var body = all.Take(all.Count - ownerCount).ToList();
            _homeStart = body.FindIndex(m => m.Kind == PlanMountKind.Tmpfs && string.Equals(m.Path, c.Home, StringComparison.Ordinal));
            _homeEnd = body.FindIndex(m => m.Kind == PlanMountKind.Deny && string.Equals(m.Path, c.StateDir, StringComparison.Ordinal));
            for (var i = 0; i < body.Count; i++)
            {
                Add(body[i], i);
            }

            var session = _out.FindIndex(m => m.Kind == PlanMountKind.ReadOnly && string.Equals(m.Path, c.SessionHome, StringComparison.Ordinal));
            _out[session] = _out[session] with { Reason = "this launch's session home; the agent can't change it" };   // the shared reason names files a Mac keeps elsewhere
            _out.Add(new PlanMount(SandboxPaths.SeatbeltAgentFiles(c.RunArea), PlanMountKind.ReadOnly, Reason: "the Step's settings file and MCP config; the agent can't change them", Optional: true) { ResolveRealPath = true });
            _out.AddRange(all.Skip(all.Count - ownerCount));   // the owner's denies stay the last word
            return _out;
        }

        internal List<PlanEnvVar> Environment(IReadOnlyList<PlanEnvVar> env)
        {
            var result = env.Select(e => string.Equals(e.Name, "HOME", StringComparison.Ordinal) ? e with { Value = _homeDir } : e.Value is { } v ? e with { Value = Rebase(v) } : e).ToList();
            if (!result.Exists(e => string.Equals(e.Name, "AW_STATE_DIR", StringComparison.Ordinal)))
            {
                var at = result.FindIndex(e => string.Equals(e.Name, "HOME", StringComparison.Ordinal)) + 1;
                result.Insert(at, new PlanEnvVar("AW_STATE_DIR", c.StateDir, EnvironmentAllowlist.Names["AW_STATE_DIR"]));   // why: the hooks default to $HOME/.agentic-workflow, and HOME is no longer the real one
            }

            // why: the real logs, probe and digests folders are denied here, so the hooks write to the run area's spool. Seatbelt only: on Bubblewrap the hooks' defaults already land on the mounts, and the extra --setenv pairs would push a launch's argv toward tmux's command size cap.
            var hooks = result.FindIndex(e => string.Equals(e.Name, "AW_STATE_DIR", StringComparison.Ordinal)) + 1;
            result.InsertRange(hooks, [HookDir("AW_LOG_DIR", "logs"), HookDir("AW_PROBE_DIR", "probe"), HookDir("AW_DIGEST_DIR", "digests")]);

            // why: Claude Code makes a folder under /tmp/claude-<uid> before each command, whatever TMPDIR says, and /tmp here is the shared one (#6230)
            const string claudeTemp = "CLAUDE_CODE_TMPDIR";
            var temp = result.FindIndex(e => string.Equals(e.Name, "TMPDIR", StringComparison.Ordinal));
            result.Insert(temp + 1, new PlanEnvVar(claudeTemp, result[temp].Value, EnvironmentAllowlist.Names[claudeTemp]));

            return result;
        }

        private PlanEnvVar HookDir(string name, string folder) => new(name, Rebase($"{c.StateDir}/{folder}"), EnvironmentAllowlist.Names[name]);

        private void Add(PlanMount m, int index)
        {
            if (Dropped(m))
            {
                return;
            }

            if (m is { Kind: PlanMountKind.Tmpfs, PrivateScratch: true })
            {
                _out.Add(m with { Kind = PlanMountKind.ReadWrite });   // why: Seatbelt has no tmpfs; the .NET runtime's private scratch directory gets a write allowance on its real path, any other tmpfs is denied
            }
            else if (m.Kind is PlanMountKind.Tmpfs or PlanMountKind.Deny)
            {
                AddDeny(m);
            }
            else if (string.Equals(m.Path, _control, StringComparison.Ordinal))
            {
                AddControl();
            }
            else if (m.Source is { } real)
            {
                AddRemapped(m, real);
            }
            else
            {
                AddDirect(m, index);
            }
        }

        private void AddDirect(PlanMount m, int index)
        {
            _out.Add(NeedsRealPath(m, index) ? m with { ResolveRealPath = true } : m);
            AddHomeLink(m, index);
            if (m.Kind == PlanMountKind.ReadWrite && string.Equals(m.Path, c.Request.Host.SindriHome + "/launches", StringComparison.Ordinal))
            {
                _out.Add(new PlanMount(c.Request.Host.SindriHome + "/launch/pgroups", PlanMountKind.ReadWrite, Reason: "the watchdog's process-group files: session wrap writes the memory-kill record here and removes its own group id file (no cgroups on macOS)"));
            }
        }

        private bool NeedsRealPath(PlanMount m, int index) =>
            m.ResolveRealPath
            || IsNestedHomeMount(m, index)
            || string.Equals(m.Path, c.Request.Paths.RunDirectory, StringComparison.Ordinal)
            || (c.Request.Paths.Worktree is { } wt && string.Equals(m.Path, wt, StringComparison.Ordinal))
            || (c.Request.Host.CsBinDir.Length > 0 && string.Equals(m.Path, c.Request.Host.CsBinDir, StringComparison.Ordinal));

        // why: nested mounts under the denied home (such as ~/.nuget/packages, ~/.npm/_cacache, ~/Library/Caches/ms-playwright) need literal file-read-metadata on their intermediate ancestor directories
        // so realpath() (e.g. .NET AssemblyLoadContext loading Roslyn analyzers from ~/.nuget/packages, or Playwright locating Chromium) does not fail with EACCES.
        private bool IsNestedHomeMount(PlanMount m, int index) =>
            index > _homeStart
            && (_homeEnd < 0 || index < _homeEnd)
            && m.Kind is PlanMountKind.ReadOnly or PlanMountKind.ReadWrite
            && m.Path.StartsWith(c.Home + "/", StringComparison.Ordinal)
            && m.Path.IndexOf('/', c.Home.Length + 1) > 0;

        // Seatbelt needs none of these: its /dev, /proc and /run are the host's, and there is no net directory (the agent reaches the real ports).
        private static bool Dropped(PlanMount m) =>
            m.Kind is PlanMountKind.Dev or PlanMountKind.Proc || string.Equals(m.Path, "/run/sindri/net", StringComparison.Ordinal) || (m.Kind == PlanMountKind.Tmpfs && string.Equals(m.Path, "/run", StringComparison.Ordinal));

        private void AddDeny(PlanMount m)
        {
            var isHome = string.Equals(m.Path, c.Home, StringComparison.Ordinal);
            var deny = new PlanMount(m.Path, PlanMountKind.Deny, Reason: isHome ? "the owner's real home: HOME is this run's own folder, and only the entries below are allowed" : m.Reason);
            _out.Add(deny);
            var back = _out.Where(x => _moved.Contains(x) && Under(x.Path, deny.Path)).ToList();
            _ = _out.RemoveAll(x => _moved.Contains(x) && Under(x.Path, deny.Path));
            _out.AddRange(back);
            if (isHome)
            {
                var home = new PlanMount(_homeDir, PlanMountKind.PerLaunchDir, Reason: "HOME for this run: links to the home entries the session may use, thrown away with the run") { ResolveRealPath = true };
                _ = _moved.Add(home);
                _out.Add(home);
            }
        }

        private void AddControl()
        {
            var endpoint = c.Request.Host.SindriHome + "/control.json";
            _out.Add(new PlanMount(endpoint, PlanMountKind.ReadOnly, Reason: "the real endpoint file the session home's control.json links to"));
            _out.Add(new PlanMount(_control, PlanMountKind.Link, endpoint, Reason: "a link to the real endpoint file: no forwarder, the agent reaches Sindri's own port"));
        }

        private void AddRemapped(PlanMount m, string real)
        {
            if (string.Equals(m.Path, "/tmp", StringComparison.Ordinal))
            {
                var temp = SandboxPaths.SeatbeltTemp(c.Request.Launch);   // why: a short path, so a unix socket under TMPDIR fits in 104 bytes
                _rebase.Add((m.Path, temp));
                var scratch = new PlanMount(temp, PlanMountKind.PerLaunchDir, Reason: m.Reason);
                _ = _moved.Add(scratch);
                _out.Add(scratch);
                return;
            }

            if (string.Equals(m.Path, _current, StringComparison.Ordinal))
            {
                _out.Add(m with { Source = null, ResolveRealPath = true, Reason = "the wrappers exec into 'current': the real link exists, and its stamp is allowed above" });
                return;
            }

            AddRemappedLoginLink(m, real);

            _rebase.Add((m.Path, real));
            var host = m with { Path = real, Source = null, ResolveRealPath = m.ResolveRealPath || m.Kind == PlanMountKind.PerLaunchDir };
            _ = _moved.Add(host);
            _out.Add(host);
        }

        private void AddRemappedLoginLink(PlanMount m, string real)
        {
            var logins = c.Request.Login?.Mounts.Select(x => x.SandboxPath).ToList() ?? [];
            if (logins.Exists(r => Under(m.Path, r) && !string.Equals(m.Path, r, StringComparison.Ordinal)) && !_linked.Exists(l => Under(m.Path, l)))
            {
                _linked.Add(m.Path);
                _out.Add(new PlanMount(Rebase(m.Path), PlanMountKind.Link, real, Reason: m.Reason));   // the CLI writes under its config directory, so that folder is a link into the owner's
            }
            else if (c.Request.Login is { Environment.Count: 0 } && m.Path.StartsWith(c.Home + "/", StringComparison.Ordinal) && logins.Contains(m.Path, StringComparer.Ordinal))
            {
                // why: Antigravity reads $HOME/.gemini with no config-dir override env var, so the run's HOME needs a link to its staged login directory
                _out.Add(new PlanMount($"{_homeDir}/{m.Path[(c.Home.Length + 1)..]}", PlanMountKind.Link, real, Reason: m.Reason));
            }
        }

        private void AddHomeLink(PlanMount m, int index)
        {
            var inZone = index > _homeStart && (_homeEnd < 0 || index < _homeEnd);
            if (inZone && m.Kind is PlanMountKind.ReadOnly or PlanMountKind.ReadWrite && m.Path.StartsWith(c.Home + "/", StringComparison.Ordinal))
            {
                _out.Add(new PlanMount($"{_homeDir}/{m.Path[(c.Home.Length + 1)..]}", PlanMountKind.Link, m.Path, Reason: m.Reason, Optional: m.Optional));
            }
        }

        // why: a value already under one of this computer's own folders moves only by an entry for a folder there (the hooks' folders under the state folder), never because that folder happens to lie under /tmp
        private string Rebase(string path)
        {
            if (Under(path, c.RunArea))
            {
                return path;   // the run area never moves
            }

            var own = OnThisComputer(path);
            foreach (var (from, to) in _rebase.OrderByDescending(r => r.From.Length))
            {
                if (Under(path, from) && (!own || OnThisComputer(from)))
                {
                    return to + path[from.Length..];
                }
            }

            return path;
        }

        private bool OnThisComputer(string path)
        {
            string?[] folders = [c.RunArea, c.StateDir, c.Request.Host.SindriHome, SessionHomePaths.Sessions(c.Request.Host.SindriHome), c.Worktree];
            return folders.Any(f => f is not null && Under(path, f));
        }
    }
}
