using System.Globalization;
using System.Text;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// Renders a Seatbelt plan as an SBPL profile for 'sandbox-exec -p' (sandbox spec §3.1, §3.2, SB-9). Pure. SBPL applies the LAST rule that matches, so the profile replays the mount stack in order:
/// a deny followed by an allow under it renders in that order, and the owner's denies come last.
/// </summary>
public static class SeatbeltProfile
{
    private static readonly string[] _systemLinks = ["/var", "/tmp", "/etc"];

    /// <summary>Renders the profile.</summary>
    /// <param name="plan">A plan built for <see cref="SandboxMechanism.Seatbelt"/>.</param>
    /// <param name="runArea">The launch's run area: unix sockets may be bound under it (and under the launch's short temp directory).</param>
    /// <param name="canonical">Maps a path to the one Seatbelt matches; null uses <see cref="MacOsCanonical"/>. The adapter passes one that also resolves the symlinks it finds on the box.</param>
    /// <returns>The profile text.</returns>
    public static string Render(SandboxPlan plan, string runArea, Func<string, string>? canonical = null) => RenderCore(plan, runArea, canonical, process: false);

    private static string RenderCore(SandboxPlan plan, string runArea, Func<string, string>? canonical, bool process)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrEmpty(runArea);
        var path = canonical ?? MacOsCanonical;
        var sb = new StringBuilder();
        Header(sb, plan, runArea, path, process);
        List<(PlanMount Mount, string Path)> done = [];
        HashSet<string> metadataAllowed = new(StringComparer.Ordinal);
        foreach (var mount in plan.Mounts)
        {
            if (mount.Kind is PlanMountKind.Link or PlanMountKind.Dev or PlanMountKind.Proc || string.Equals(mount.Path, "/", StringComparison.Ordinal))
            {
                continue;   // a link needs no rule (the rule is on its target), and the root is the default: readable, not writable
            }

            var real = path(mount.Path);
            if (mount.Kind is PlanMountKind.Deny or PlanMountKind.Tmpfs)
            {
                _ = metadataAllowed.RemoveWhere(p => Under(p, real));
            }

            Entry(sb, mount, real, done, metadataAllowed);
            done.Add((mount, real));
        }

        if (!process)
        {
            AppendMacOsToolchainRules(sb);
        }

        return sb.ToString();
    }

    // why: one definition of the shared temp names, for the profile and for the check of Sindri's places
    internal const string XcrunDatabase = "^/private/var/folders/[^/]+/[^/]+/T/xcrun_db[^/]*";
    internal const string SharedTemp = "^/private/tmp/(MSBuild[^/]*|[0-9a-f]+)";

    private static void AppendMacOsToolchainRules(StringBuilder sb)
    {
        // why: Apple CLT shims (/usr/bin/git, xcrun) atomically write xcrun_db in DARWIN_USER_TEMP_DIR regardless of TMPDIR;
        // SBPL is last-match-wins, so this narrow rule must come AFTER the per-user TMPDIR deny mount above.
        _ = sb.AppendLine("; Apple Command Line Tools shims (/usr/bin/git, xcrun) write xcrun_db in DARWIN_USER_TEMP_DIR")
            .AppendLine($"(allow file-read* file-write* (regex #\"{XcrunDatabase}$\"))");

        // why: MSBuild on macOS hardcodes /tmp/MSBuild<pid> and Microsoft.Testing.Platform (dotnet test) hardcodes /tmp/<32-hex-guid> (resolved to /private/tmp/...) for named pipes regardless of TMPDIR;
        // allowing only those patterns lets multi-node dotnet restore/build and dotnet test communicate without opening /private/tmp broadly (note: Apple SBPL regex has no {N} brace quantifier).
        _ = sb.AppendLine("; MSBuild worker nodes (/tmp/MSBuild*) and dotnet test MTP IPC (/tmp/<hex>) hardcode named pipes in /tmp on macOS regardless of TMPDIR")
            .AppendLine($"(allow file-read* file-write* (regex #\"{SharedTemp}$\"))")
            .AppendLine($"(allow network-bind (local unix-socket (regex #\"{SharedTemp}$\")))")
            .AppendLine($"(allow network-inbound (local unix-socket (regex #\"{SharedTemp}$\")))")
            .AppendLine($"(allow network-outbound (remote unix-socket (regex #\"{SharedTemp}$\")))");
    }

    /// <summary>Renders the profile of a plain process's plan (a toolkit; built by <see cref="ProcessSandboxPlanner"/> for <see cref="SandboxMechanism.Seatbelt"/>): the plan is rewritten for Seatbelt first.</summary>
    /// <param name="plan">The process plan.</param>
    /// <param name="runArea">The process's run area.</param>
    /// <param name="canonical">Maps a path to the one Seatbelt matches; null uses <see cref="MacOsCanonical"/>, as <see cref="Render"/> does.</param>
    /// <returns>The profile text.</returns>
    public static string RenderProcess(SandboxPlan plan, string runArea, Func<string, string>? canonical = null) => RenderCore(SeatbeltProcessPlan.Rewrite(plan), runArea, canonical, process: true);

    /// <summary>macOS resolves /var, /tmp and /etc to /private/var, /private/tmp and /private/etc, and Seatbelt matches the resolved path.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>The path with those three prefixes (the path itself or anything under it, not a longer name such as /variable) rewritten.</returns>
    public static string MacOsCanonical(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _systemLinks.Any(p => string.Equals(path, p, StringComparison.Ordinal) || path.StartsWith(p + "/", StringComparison.Ordinal)) ? "/private" + path : path;
    }

    /// <summary>Returns the denied paths in <paramref name="plan"/> that receive literal-only <c lang="text">file-read-metadata</c> as ancestors of a realpath-resolved mount (worktree, run directory, HOME).</summary>
    /// <param name="plan">The Seatbelt plan.</param>
    /// <returns>The denied paths whose literal directory metadata is intentionally allowed for traversal and <c lang="text">getcwd()</c>.</returns>
    public static IReadOnlySet<string> TraversalAncestors(SandboxPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var ancestors = new HashSet<string>(StringComparer.Ordinal);
        List<PlanMount> seen = [];
        foreach (var mount in plan.Mounts)
        {
            if (mount.Kind is PlanMountKind.Deny or PlanMountKind.Tmpfs)
            {
                _ = ancestors.RemoveWhere(p => Under(p, mount.Path));
            }
            else if (mount.ResolveRealPath)
            {
                AddTraversalAncestors(mount.Path, seen, ancestors);
            }

            seen.Add(mount);
        }

        return ancestors;
    }

    private static void AddTraversalAncestors(string path, List<PlanMount> seen, HashSet<string> ancestors)
    {
        for (var i = path.LastIndexOf('/'); i > 0; i = path.LastIndexOf('/', i - 1))
        {
            var parent = path[..i];
            if (seen.Exists(d => d.Kind is PlanMountKind.Deny or PlanMountKind.Tmpfs && Under(parent, d.Path)))
            {
                _ = ancestors.Add(parent);
            }
        }
    }

    private static void Header(StringBuilder sb, SandboxPlan plan, string runArea, Func<string, string> canonical, bool process)
    {
        var net = plan.Network;
        _ = sb.AppendLine("(version 1)")
            .AppendLine("(allow default)")
            .AppendLine("; no network namespace on macOS: everything is denied, then only Sindri's port and the egress proxy's, on this machine")
            .AppendLine("(deny network*)")
            .AppendLine(Ports(plan, net, process))
            .AppendLine(UnixSockets(plan, runArea, canonical))
            // why: denying ~/Library/Keychains blocks file-based login.keychain-db (opened in-process by Security.framework), while denying securityd/secd blocks the Data Protection Keychain.
            // Denying /usr/bin/security and the SecurityAgent/authhost Mach services also prevents go-keyring (agy) or Security.framework from popping macOS "Keychain Not Found" GUI modals.
            // com.apple.SecurityServer stays reachable because .NET's Apple SecureTransport / CSSM_ModuleLoad() needs it for HTTPS TLS handshakes (NuGet restore and vulnerability audit).
            .AppendLine("; the Keychain service: a Step never reads the owner's Keychain or pops Keychain modals (login.keychain-db is denied on disk; securityd/secd/agent and /usr/bin/security are denied); SecurityServer stays open for .NET TLS")
            .AppendLine("(deny mach-lookup (global-name \"com.apple.securityd\") (global-name \"com.apple.securityd.xpc\") (global-name \"com.apple.secd\") (global-name \"com.apple.security.agent\") (global-name \"com.apple.security.agent.login\") (global-name \"com.apple.security.authhost\"))")
            .AppendLine("(deny process-exec (literal \"/usr/bin/security\"))")
            // Known gap, on purpose: loopback stays strict. A test that starts its own localhost server (Kestrel on :0, a dev server) can't run in a Mac Step,
            // because a Mac's loopback is shared with the owner's own services, serve included.
            .AppendLine("; nothing is writable until a rule below says so")
            .AppendLine("(deny file-write* (subpath \"/\"))")
            .AppendLine("; the terminal and the null device")
            .AppendLine("(allow file-write* (literal \"/dev/null\"))")
            .AppendLine("(allow file-write* (literal \"/dev/tty\"))")
            .AppendLine("(allow file-write* (literal \"/dev/ptmx\"))")
            .AppendLine("(allow file-write* (regex #\"^/dev/ttys[0-9]+$\"))");
    }

    // why: (deny network*) also kills unix sockets, which MSBuild's worker nodes and the build server use (named pipes in TMPDIR); they may bind and connect under the run area and the launch's short temp directory only.
    private static string UnixSockets(SandboxPlan plan, string runArea, Func<string, string> canonical)
    {
        var areas = new[] { runArea, SandboxPaths.SeatbeltTemp(plan.Launch) }.Select(a => $"(subpath \"{Escape(canonical(a))}\")").ToList();
        var rules = areas.SelectMany(a => new[]
        {
            $"(allow network-bind (local unix-socket {a}))",
            $"(allow network-inbound (local unix-socket {a}))",
            $"(allow network-outbound (remote unix-socket {a}))",
        });
        return "; unix sockets under the run area and the launch's short temp directory only\n" + string.Join('\n', rules);
    }

    // A process reaches nothing on this machine but its egress proxy, and only when it declared a host group: Sindri's own port stays closed.
    private static string Ports(SandboxPlan plan, PlanNetwork net, bool process) =>
        process
            ? plan.Network.Groups.Count > 0 ? Port(net.ProxyPort) : "; this process declared no host: no loopback port is open"
            : net.AllowLoopback
                ? "; Antigravity binds an embedded language server on 127.0.0.1:0 (no network namespace on macOS); external egress stays locked to the proxy\n"
                  + "(allow network-bind (local ip \"localhost:*\"))\n"
                  + "(allow network-inbound (local ip \"localhost:*\"))\n"
                  + "(allow network-outbound (remote ip \"localhost:*\"))"
                  + (net.RemotePort is { } remote ? "\n" + string.Create(CultureInfo.InvariantCulture, $"(deny network-outbound (remote ip \"localhost:{remote}\"))") : string.Empty)
                : Port(net.SindriPort) + "\n" + Port(net.ProxyPort) + (net.InferencePort is { } port ? "\n" + Port(port) : string.Empty);

    private static string Port(int port) => string.Create(CultureInfo.InvariantCulture, $"(allow network-outbound (remote ip \"localhost:{port}\"))");

    private static void Entry(StringBuilder sb, PlanMount mount, string path, List<(PlanMount Mount, string Path)> done, HashSet<string> metadataAllowed)
    {
        var target = $"(subpath \"{Escape(path)}\")";
        var denied = done.Exists(d => d.Mount.Kind is PlanMountKind.Deny or PlanMountKind.Tmpfs && Under(path, d.Path));
        var writable = done.Exists(d => d.Mount.Kind is PlanMountKind.ReadWrite or PlanMountKind.PerLaunchDir or PlanMountKind.State && Under(path, d.Path));
        var rules = Rules(mount.Kind, target, denied, writable);
        AddRealPathMetadata(mount, path, done, metadataAllowed, rules);
        if (writable && mount.Kind == PlanMountKind.ReadOnly && path.EndsWith("/.git", StringComparison.Ordinal))
        {
            rules.Add($"(deny file-write-unlink (literal \"{Escape(path)}\"))");   // why: a standalone clone's git metadata can't be renamed away from under its read-only rule ('mv .git .git.bak')
        }

        if (rules.Count == 0)
        {
            return;
        }

        _ = sb.Append("; ").AppendLine(Comment(mount));
        foreach (var rule in rules)
        {
            _ = sb.AppendLine(rule);
        }
    }

    private static void AddRealPathMetadata(PlanMount mount, string path, List<(PlanMount Mount, string Path)> done, HashSet<string> metadataAllowed, List<string> rules)
    {
        if (mount.ResolveRealPath)
        {
            // macOS getcwd() and realpath() stat each ancestor directory up to '/'. Grant file-read-metadata ONLY on the literal ancestor directories, never file-read-data or subpath.
            for (var i = path.LastIndexOf('/'); i > 0; i = path.LastIndexOf('/', i - 1))
            {
                var parent = path[..i];
                if (done.Exists(d => d.Mount.Kind is PlanMountKind.Deny or PlanMountKind.Tmpfs && Under(parent, d.Path)) && metadataAllowed.Add(parent))
                {
                    rules.Add($"(allow file-read-metadata (literal \"{Escape(parent)}\"))");
                }
            }
        }
    }

    private static List<string> Rules(PlanMountKind kind, string target, bool denied, bool writable)
    {
        if (kind is PlanMountKind.Deny or PlanMountKind.Tmpfs)
        {
            return [$"(deny file-read* file-write* {target})"];
        }

        if (kind is PlanMountKind.ReadWrite or PlanMountKind.PerLaunchDir or PlanMountKind.State)
        {
            return [denied ? $"(allow file-read* file-write* {target})" : $"(allow file-write* {target})"];
        }

        List<string> rules = [];
        if (denied)
        {
            rules.Add($"(allow file-read* {target})");   // an earlier deny covers it
        }

        if (writable)
        {
            rules.Add($"(deny file-write* {target})");   // an earlier writable entry covers it
        }

        return rules;
    }

    private static string Comment(PlanMount mount) => (mount.Reason.Length > 0 ? mount.Reason : mount.Path).Replace('\n', ' ').Replace('\r', ' ');

    // SBPL string literals take the usual backslash escapes: a quote or a backslash in a path would otherwise end the string or start an escape.
    private static string Escape(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);

    private static bool Under(string path, string directory) =>
        string.Equals(path, directory, StringComparison.Ordinal) || path.StartsWith(directory.TrimEnd('/') + "/", StringComparison.Ordinal);
}
