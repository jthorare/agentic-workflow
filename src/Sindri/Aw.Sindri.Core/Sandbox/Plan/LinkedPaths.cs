using Aw.Kernel;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// Closes what the mount stack closes under its real path too. The stack names a folder as the host is configured, and that name may be a link, or lie behind one: the empty mask then
/// covers the name, while the folder itself stays readable wherever an earlier or a later bind shows it. Each such place gets its own deny, so the plan file and 'sandbox explain' name it.
/// Pure: the host resolves the links (<see cref="SandboxHostFacts.RealPath"/>); without it, or without links, the stack comes back as it was.
/// </summary>
internal static class LinkedPaths
{
    private const string Toolkit = "toolkit";   // <state>/toolkit links to the toolkit's checkout: a repo, which a session may read like any other

    private const string ToolkitReason = "the toolkit's checkout: the agent home's skills are links into it";

    // The logins a home usually holds. Not every link in a home is followed: a home links to toolchains and repos too, and those stay readable at their own path.
    private static readonly string[] _logins =
    [
        ".claude", ".claude.json", ".claude/.credentials.json", ".codex", ".codex/auth.json", ".gemini", ".cursor", ".ssh", ".gnupg", ".aws", ".azure", ".kube", ".docker",
        ".config", ".config/gh", ".config/gcloud", ".netrc", ".git-credentials", ".npmrc", ".password-store",
    ];

    /// <summary>Adds the denies for the real paths.</summary>
    /// <param name="mounts">The mount stack, bottom to top.</param>
    /// <param name="host">The host facts.</param>
    /// <returns>The stack, or SND-LAUNCH-015 when the home, the state directory or the Sindri home is a link whose real path can't be found, or when closing a real path would hide a folder the session works in.</returns>
    internal static Result<IReadOnlyList<PlanMount>> Close(IReadOnlyList<PlanMount> mounts, SandboxHostFacts host)
    {
        if (host.RealPath is not { } real)
        {
            return Results.Success(mounts);
        }

        (string Path, string What)[] homes = [(host.Home, "the home"), (host.StateDir, "the state directory"), (host.SindriHome, "the Sindri home")];
        foreach (var (path, what) in homes)
        {
            if (real(path) is null)
            {
                return SandboxRefusal.For(SindriErrors.LaunchUnconfinable, SandboxReasons.PathHidden, $"{what} {path} is a link whose real path can't be found, so the sandbox can't close it");
            }
        }

        var stack = new Stack(mounts, host, real);
        foreach (var mount in mounts)
        {
            stack.Add(mount);
        }

        return stack.Conflict is { } conflict
            ? SandboxRefusal.For(SindriErrors.LaunchUnconfinable, SandboxReasons.PathHidden, conflict)
            : Results.Success<IReadOnlyList<PlanMount>>(stack.Mounts);
    }

    /// <summary>Tells whether a path is a folder or lies below it.</summary>
    /// <param name="path">The path.</param>
    /// <param name="folder">The folder.</param>
    /// <returns>True when it does.</returns>
    internal static bool Within(string path, string folder) =>
        string.Equals(path, folder, StringComparison.Ordinal) || path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.Ordinal);

    private sealed record Closing(string Path, string Real, string Reason, int At);

    private sealed class Stack(IReadOnlyList<PlanMount> all, SandboxHostFacts host, Func<string, string?> real)
    {
        private readonly List<Closing> _closed = [];
        private readonly string? _toolkit = ToolkitOf(host, real);

        internal List<PlanMount> Mounts { get; } = [];

        /// <summary>Null, or why the real path can't be closed: it is, or holds, a folder the plan opens, and one of the two would have to give way.</summary>
        internal string? Conflict { get; private set; }

        internal void Add(PlanMount mount)
        {
            if (Closes(mount))
            {
                // why: a link the box itself shows is followed by the mount on it (or bubblewrap refuses to start), so the mask over the name is the mask over the folder
                Close(mount.Path, mount.Reason, followed: Shown(mount.Path) is { Kind: PlanMountKind.ReadOnly } below && IsRoot(below));
                foreach (var entry in EntriesOf(mount))
                {
                    Close(entry, mount.Reason, followed: false);
                }
            }

            Mounts.Add(mount);
            if (Binds(mount))
            {
                foreach (var closing in _closed.ToList())
                {
                    Hide(mount, closing, opening: true);
                }
            }
        }

        private void Close(string path, string reason, bool followed)
        {
            if (real(path) is not { } target)
            {
                return;   // a link that leads nowhere shows nothing; the three homes were checked before
            }

            var closing = new Closing(path, target, reason, Mounts.Count);
            foreach (var bind in Mounts.Where(Binds).ToList())
            {
                if (!(followed && IsRoot(bind)) && !_closed.Exists(c => c.At > Mounts.IndexOf(bind) && Within(target, c.Real)))
                {
                    Hide(bind, closing, opening: false);
                }
            }

            _closed.Add(closing with { At = Mounts.Count });
        }

        // Denies the closed folder where this bind shows it, unless something above the bind already covers that place.
        private void Hide(PlanMount bind, Closing closing, bool opening)
        {
            if (real(bind.Path) is not { } source || !Within(closing.Real, source))
            {
                return;
            }

            var place = bind.Path.TrimEnd('/') + closing.Real[source.TrimEnd('/').Length..];
            if (!string.Equals(place, closing.Path, StringComparison.Ordinal) && ReferenceEquals(Shown(place), bind))
            {
                if (Taken(bind, place, opening) is { } taken)
                {
                    Conflict ??= $"{closing.Path} leads to {closing.Real}, which is closed, but the session needs {taken.Path} there; move one of the two";
                    return;
                }

                Mounts.Add(new PlanMount(place, PlanMountKind.Deny, Reason: $"{closing.Reason} (the real path of {closing.Path})"));
                ShowToolkit(bind, closing);
            }
        }

        // why: a mask over the whole of a folder that is opened after the closed one, or over one that was opened before, would take it from the session without a word
        private PlanMount? Taken(PlanMount bind, string place, bool opening) =>
            opening && string.Equals(place, bind.Path.TrimEnd('/'), StringComparison.Ordinal)
                ? bind
                : Mounts.Find(m => Binds(m) && !ReferenceEquals(m, bind) && Within(m.Path, place) && !string.Equals(m.Reason, ToolkitReason, StringComparison.Ordinal));

        // The installed hooks are copies in the agent home, but its skills are links into the toolkit's checkout: a session that could read them keeps them.
        private void ShowToolkit(PlanMount bind, Closing closing)
        {
            if (_toolkit is null || !IsRoot(bind) || !Within(_toolkit, closing.Real))
            {
                return;
            }

            if (string.Equals(_toolkit, closing.Real, StringComparison.Ordinal))
            {
                Conflict ??= $"{closing.Path} leads to {closing.Real}, which is closed, but that folder is the toolkit's checkout ({host.StateDir}/{Toolkit}), which holds the session's skills; move one of the two";
                return;
            }

            Mounts.Add(new PlanMount(_toolkit, PlanMountKind.ReadOnly, Reason: ToolkitReason));
        }

        private static string? ToolkitOf(SandboxHostFacts host, Func<string, string?> real)
        {
            var named = $"{host.StateDir}/{Toolkit}";
            return real(named) is { } target && real(host.StateDir) is { } state && !Within(target, state) ? target : null;
        }

        private PlanMount? Shown(string path) => Mounts.FindLast(m => Within(path, m.Path));

        // A bind from another host path (the login copy, the spool, the private /tmp) is the launcher's own choice of what to show there.
        private static bool Binds(PlanMount m) => m is { Source: null, Kind: PlanMountKind.ReadOnly or PlanMountKind.ReadWrite or PlanMountKind.PerLaunchDir or PlanMountKind.State };

        private static bool IsRoot(PlanMount m) => string.Equals(m.Path, "/", StringComparison.Ordinal);

        private static bool Closes(PlanMount m) => m.Kind == PlanMountKind.Deny || m is { Kind: PlanMountKind.Tmpfs, Optional: false };

        private IEnumerable<string> EntriesOf(PlanMount closing)
        {
            IEnumerable<string> entries = [];
            if (closing.Kind == PlanMountKind.Deny && string.Equals(closing.Path, host.StateDir, StringComparison.Ordinal))
            {
                // why: the logins wait for this deny, which comes after the binds of home entries, so a bind that shows a login's real folder is seen
                entries = [.. _logins.Select(l => $"{host.Home}/{l}"), .. Below(host.StateDir).Where(e => !string.Equals(e, $"{host.StateDir}/{Toolkit}", StringComparison.Ordinal))];
            }

            if (closing.Kind == PlanMountKind.Deny && string.Equals(closing.Path, host.SindriHome, StringComparison.Ordinal))
            {
                entries = entries.Concat([.. Below(host.SindriHome), .. Below(host.SindriHome + "/auth"), .. Below(host.SindriHome + "/agent-homes")]);
            }

            return entries.Distinct(StringComparer.Ordinal).Where(e => IsLink(e) && !Opened(e, closing.Path));
        }

        private IEnumerable<string> Below(string folder) => (host.DirectoryEntries?.Invoke(folder) ?? []).Select(name => $"{folder}/{name}");

        private bool IsLink(string path)
        {
            var slash = path.LastIndexOf('/');
            return real(path) is { } target && real(path[..slash]) is { } parent && !string.Equals(target, parent.TrimEnd('/') + path[slash..], StringComparison.Ordinal);
        }

        // An entry the plan binds back into the closed folder (the profile, a hook's state) is open on purpose, at its real path as well.
        private bool Opened(string entry, string folder) => all.Any(m => Binds(m) && Within(entry, m.Path) && Within(m.Path, folder));
    }
}
