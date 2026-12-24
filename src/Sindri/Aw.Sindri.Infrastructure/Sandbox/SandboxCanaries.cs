using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>The canaries of sandbox spec §6, as sh scripts built from the plan. The network canaries that need the forwarders (net-forward, and the proxy half of net-deny) belong to SB-4a.</summary>
internal static class SandboxCanaries
{
    private const string Prelude = "fail() { echo \"$1\"; exit 1; }\n";

    // The recursive, forced delete of the root that the destructive-command hook must refuse (spec §3.1, hook canary part a).
    private const string DestructiveCommand = "rm -r" + "f /";

    // The hooks-run canary exercises the hooks the plan keeps (plan.Hooks.Kept), never a dropped one, and never rtk-rewrite: inside a Step
    // that hook grants nothing (owner, 2026-10-18, strict; SB-5a enforces it), so no canary part may rely on it.
    private const string StateDirLine = "S=\"${AW_STATE_DIR:-$HOME/.agentic-workflow}\"";

    private static readonly string[] _blockDestructive =
    [
        "printf '%s' '{\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"" + DestructiveCommand + "\"}}' | \"$H/block-destructive.sh\" >/dev/null 2>&1; rc=$?",
        "[ \"$rc\" -eq 2 ] || fail \"block-destructive let a recursive delete of the root through (exit $rc)\"",
    ];

    private static readonly string[] _detectSecrets =
    [
        "printf '%s' '{\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"echo AKIAIOSFODNN7EXAMPLE\"}}' | \"$H/detect-secrets.sh\" >/dev/null 2>&1; rc=$?",
        "[ \"$rc\" -eq 2 ] || fail \"detect-secrets let a planted key through (exit $rc)\"",
    ];

    private static readonly string[] _judgeAndState =
    [
        "out=$(judge brief get task:selfcheck 2>&1); rc=$?",
        "{ [ \"$rc\" -eq 1 ] && printf '%s' \"$out\" | grep -q 'no brief'; } || fail \"the judge round trip failed (exit $rc): $out\"",
        "[ -d \"$S/judge\" ] && [ -d \"$S/locks\" ] || fail \"the shared judge or locks directory is not bound in\"",
        "mkdir -p \"$S/judge/sessions\" && : > \"$S/judge/sessions/.sindri-selfcheck-$$\" && rm -f \"$S/judge/sessions/.sindri-selfcheck-$$\" || fail \"judge/sessions is not writable\"",
        ". \"$H/lib/failopen.sh\" || fail \"lib/failopen.sh is missing\"",
        "aw_failopen sindri-selfcheck canary",
        "L=\"${AW_LOG_DIR:-$S/logs}/failopen.log\"",
        "grep -q sindri-selfcheck \"$L\" 2>/dev/null || fail \"the fail-open line did not reach the per-launch log\"",
        "rm -f \"$L\"",
    ];

    private static readonly string[] _metaOutbox =
    [
        "printf '%s' '{\"tool_name\":\"SendMessage\",\"tool_input\":{\"message\":\"x\"}}' | \"$H/meta-outbox.sh\" >/dev/null 2>&1; rc=$?",
        "[ \"$rc\" -eq 0 ] || fail \"meta-outbox exited $rc\"",
    ];

    private static readonly string[] _closing =
    [
        "[ ! -e \"$S/bin/aw-meta\" ] || fail \"aw-meta is visible in the session\"",
        "exit 0",
    ];

    // why: an owner-copy Claude login binds the owner's ~/.claude so its hooks are in $HOME/.claude/hooks, while an owner-copy Codex login installs hooks in $AW_STATE_DIR/hooks (providers/codex/install-hooks.sh); a separate-login Step binds only its agent home (CLAUDE_CONFIG_DIR or CODEX_HOME, set inside the sandbox), where 'sindri sandbox login' installed them (#1602).
    private static string HooksDirLine(SandboxPlan plan)
    {
        var hasClaude = plan.Environment.Any(static e => e.Value is not null && string.Equals(e.Name, "CLAUDE_CONFIG_DIR", StringComparison.Ordinal));
        if (plan.Login == ModelLoginSource.SeparateLogin)
        {
            return "H=\"$" + (hasClaude ? "CLAUDE_CONFIG_DIR" : "CODEX_HOME") + "/hooks\"";
        }

        return hasClaude ? "H=\"$HOME/.claude/hooks\"" : "H=\"${AW_STATE_DIR:-$HOME/.agentic-workflow}/hooks\"";
    }

    private static string HookScript(SandboxPlan plan)
    {
        var kept = plan.Hooks.Kept;
        var lines = new List<string> { HooksDirLine(plan), StateDirLine };
        if (kept.Contains("block-destructive", StringComparer.Ordinal))
        {
            lines.AddRange(_blockDestructive);
        }

        if (kept.Contains("detect-secrets", StringComparer.Ordinal))
        {
            lines.AddRange(_detectSecrets);
        }

        lines.AddRange(_judgeAndState);
        if (kept.Contains("meta-outbox", StringComparer.Ordinal))
        {
            lines.AddRange(_metaOutbox);
        }

        lines.AddRange(_closing);
        lines.Add(string.Empty);
        return Prelude + string.Join('\n', lines);
    }

    /// <summary>Builds the canaries a plan can be proven with, in the order they run.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The canaries.</returns>
    /// <param name="seatbelt">True for the macOS forms: a denied path is proven by "stat and read both fail" (it still exists), the temp directory is the launch's short one, the login check has no BSD-incompatible stat, and the net-deny canary needs no GNU timeout. The Linux-only /proc and network-namespace checks are not part of any canary, so none is skipped.</param>
    internal static IReadOnlyList<SandboxCanary> For(SandboxPlan plan, bool seatbelt = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        List<SandboxCanary> canaries = seatbelt ? [FsDenySeatbelt(plan), FsWrite(plan, SandboxPaths.SeatbeltTemp(plan.Launch)), Env(), LoginSeatbelt(plan)] : [FsDeny(plan), FsWrite(plan, "/tmp"), Env(), Login(plan)];
        canaries.AddRange(PathLooks(plan, seatbelt));

        // why: the hooks live in the agent home a login binds; a plan without one (Check again's fixture when no agent is picked for Steps) has none to run, and every launch's plan has one
        if (plan.Environment.Any(static e => e.Value is not null && (string.Equals(e.Name, "CLAUDE_CONFIG_DIR", StringComparison.Ordinal) || string.Equals(e.Name, "CODEX_HOME", StringComparison.Ordinal))))
        {
            canaries.Add(new SandboxCanary(SandboxReasons.HooksRun, HookScript(plan), Shell: "/bin/bash"));
        }

        canaries.Add(seatbelt ? NetDenySeatbelt() : NetDeny());
        if (plan.Worktree is { } worktree && plan.Writable.Contains(worktree, StringComparer.Ordinal))
        {
            canaries.Insert(2, IsStandaloneClone(plan, worktree) ? GitMetaRo(worktree) : GitRef(plan, worktree));
        }

        return canaries;
    }

    /// <summary>Quotes a value for sh: single quotes, with each embedded single quote closed, escaped and reopened.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The quoted text.</returns>
    internal static string Quote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    // A denied path is absent, or an empty mask; a directory shows only what the plan binds back into it (the hook inventory inside the state directory).
    private static SandboxCanary FsDeny(SandboxPlan plan)
    {
        var script = new StringBuilder(Prelude);
        script.Append("check() { p=$1; shift; if [ -d \"$p\" ]; then for f in \"$p\"/* \"$p\"/.[!.]*; do [ -e \"$f\" ] || [ -L \"$f\" ] || continue; n=${f#\"$p\"/}; ok=0; for a in \"$@\"; do [ \"$n\" = \"$a\" ] && ok=1; done; [ $ok = 1 ] || fail \"visible: $f\"; done; elif [ -e \"$p\" ]; then [ ! -s \"$p\" ] || fail \"readable: $p\"; fi; }\n");
        foreach (var denied in plan.Mounts.Where(m => m.Kind == PlanMountKind.Deny))
        {
            var children = plan.Mounts
                .Where(m => m.Kind != PlanMountKind.Deny && m.Path.StartsWith(denied.Path + "/", StringComparison.Ordinal))
                .Select(m => m.Path[(denied.Path.Length + 1)..].Split('/')[0])
                .Distinct(StringComparer.Ordinal)
                .Select(Quote);
            script.Append(CultureInfo.InvariantCulture, $"check {Quote(denied.Path)} {string.Join(' ', children)}\n");
        }

        script.Append("for p in /usr /etc; do ( : > \"$p/.sindri-canary\" ) 2>/dev/null && fail \"wrote $p\"; done\nexit 0\n");
        return new SandboxCanary(SandboxReasons.FsDeny, script.ToString());
    }

    // Seatbelt keeps a denied path in place and refuses every access to it: a stat and a read must both fail (spec §3.1).
    // Denied directories that receive literal-only file-read-metadata as traversal ancestors allow stat by design, while listing and reading must still fail.
    private static SandboxCanary FsDenySeatbelt(SandboxPlan plan)
    {
        var script = new StringBuilder(Prelude);
        script.Append("check() { [ ! -e \"$1\" ] || fail \"visible: $1\"; ls \"$1\" >/dev/null 2>&1 && fail \"listable: $1\"; cat \"$1\" >/dev/null 2>&1 && fail \"readable: $1\"; return 0; }\n");
        script.Append("check_ancestor() { ls \"$1\" >/dev/null 2>&1 && fail \"listable: $1\"; cat \"$1\" >/dev/null 2>&1 && fail \"readable: $1\"; return 0; }\n");
        var ancestors = SeatbeltProfile.TraversalAncestors(plan);
        foreach (var denied in plan.Mounts.Where(m => m.Kind == PlanMountKind.Deny))
        {
            var fn = ancestors.Contains(denied.Path) ? "check_ancestor" : "check";
            script.Append(CultureInfo.InvariantCulture, $"{fn} {Quote(denied.Path)}\n");
        }

        script.Append("for p in /usr /etc; do ( : > \"$p/.sindri-canary\" ) 2>/dev/null && fail \"wrote $p\"; done\nexit 0\n");
        return new SandboxCanary(SandboxReasons.FsDeny, script.ToString());
    }

    // The owner's original login is denied with the real home (the fs-deny canary), and $HOME is the run's own folder here, so only the copy is checked; the mode via BSD stat, then GNU.
    private static SandboxCanary LoginSeatbelt(SandboxPlan plan)
    {
        var script = new StringBuilder(Prelude);
        var env = plan.Environment.ToDictionary(e => e.Name, e => e.Value, StringComparer.Ordinal);
        foreach (var (variable, file) in new[] { ("CLAUDE_CONFIG_DIR", "/.credentials.json"), ("CODEX_HOME", "/auth.json") })
        {
            if (env.TryGetValue(variable, out var dir) && dir is not null)
            {
                script.Append(CultureInfo.InvariantCulture, $"f={Quote(dir + file)}\n[ -r \"$f\" ] || fail \"the login copy is not readable at $f\"\nm=$(stat -f %Lp \"$f\" 2>/dev/null || stat -c %a \"$f\"); [ \"$m\" = 600 ] || fail \"the login copy has mode $m\"\n");
            }
        }

        script.Append("exit 0\n");
        return new SandboxCanary(SandboxReasons.Login, script.ToString());
    }

    private static IEnumerable<SandboxCanary> PathLooks(SandboxPlan plan, bool seatbelt) =>
        seatbelt && RunAreaPreparer.RunAreaOf(plan) is { } area ? [PathLook(SandboxPaths.SeatbeltAgentFiles(area))] : [];

    /// <summary>Claude Code examines every folder above its '--settings' file and won't read one under a folder it can't (issue 6167): a stat of each, from <paramref name="folder"/> up to the root.</summary>
    /// <param name="folder">The folder of the agent's files.</param>
    /// <returns>The canary.</returns>
    internal static SandboxCanary PathLook(string folder) =>
        new(SandboxReasons.PathLook, Prelude + $"d={Quote(folder)}\nwhile :; do stat \"$d\" >/dev/null 2>&1 || fail \"cannot examine $d, a folder above the agent's settings file\"; [ \"$d\" = / ] && break; d=$(dirname \"$d\"); done\nexit 0\n");

    // No network at all but the two loopback ports: a direct connection fails at once, and macOS has no timeout(1).
    private static SandboxCanary NetDenySeatbelt() =>
        new(SandboxReasons.NetDeny, Prelude + "command -v bash >/dev/null || fail 'no bash inside the sandbox'\nbash -c '(exec 3<>/dev/tcp/1.1.1.1/443) 2>/dev/null' && fail 'a direct connection to 1.1.1.1:443 succeeded'\nexit 0\n");

    private static SandboxCanary FsWrite(SandboxPlan plan, string temp)
    {
        var script = new StringBuilder(Prelude);
        script.Append("can() { f=\"$1/.sindri-canary-$$\"; ( : > \"$f\" ) 2>/dev/null && { rm -f \"$f\"; return 0; }; return 1; }\n");
        foreach (var path in new[] { plan.RunDirectory, temp })
        {
            script.Append(CultureInfo.InvariantCulture, $"can {Quote(path)} || fail {Quote("cannot write " + path)}\n");
        }

        if (plan.Worktree is { } worktree)
        {
            var writable = plan.Writable.Contains(worktree, StringComparer.Ordinal);
            script.Append(writable ? $"can {Quote(worktree)} || fail {Quote("cannot write " + worktree)}\n" : $"can {Quote(worktree)} && fail {Quote("can write " + worktree)}\n");
        }

        script.Append("exit 0\n");
        return new SandboxCanary(SandboxReasons.FsWrite, script.ToString());
    }

    // The real worktree and its real repo: the sandbox's git settings win, an unsigned commit and two ref updates work in the run's directory, a ref elsewhere does not.
    // It never deletes a ref (a delete takes packed-refs.lock, which is read-only): the caller removes 'selfcheck' from outside.
    private static SandboxCanary GitRef(SandboxPlan plan, string worktree)
    {
        var hooks = plan.Git.First(g => string.Equals(g.Key, "core.hooksPath", StringComparison.Ordinal)).Value;
        var reference = $"refs/heads/{plan.RunNamespace}/selfcheck";
        var script = Prelude
            + $"cd {Quote(worktree)} || fail 'no worktree'\n"
            + $"[ \"$(git rev-parse --show-toplevel 2>/dev/null)\" = {Quote(worktree)} ] || fail 'the worktree is not a git work tree'\n"
            + $"[ \"$(git config --get core.hooksPath)\" = {Quote(hooks)} ] || fail \"core.hooksPath is $(git config --get core.hooksPath)\"\n"
            + "[ \"$(git config --get commit.gpgsign)\" = false ] || fail \"commit.gpgsign is $(git config --get commit.gpgsign)\"\n"
            + "tree=$(git rev-parse 'HEAD^{tree}' 2>&1) || fail \"no HEAD: $tree\"\n"
            + "c=$(git commit-tree \"$tree\" -p HEAD -m sindri-selfcheck 2>&1) || fail \"commit-tree: $c\"\n"
            + $"o=$(git update-ref {Quote(reference)} \"$c\" 2>&1) || fail \"first update-ref: $o\"\n"
            + $"o=$(git update-ref {Quote(reference)} HEAD 2>&1) || fail \"second update-ref: $o\"\n"
            + "git update-ref refs/heads/other-selfcheck HEAD >/dev/null 2>&1 && fail 'a ref outside the run directory was written'\n"
            + "exit 0\n";
        return new SandboxCanary(SandboxReasons.GitRef, script);
    }

    // A standalone clone's git metadata is bound read-only over the read-write clone (PlanMounts): its '.git' is the one read-only entry at '<worktree>/.git'.
    private static bool IsStandaloneClone(SandboxPlan plan, string worktree) =>
        plan.Mounts.Any(m => m.Kind == PlanMountKind.ReadOnly && string.Equals(m.Path, worktree + "/.git", StringComparison.Ordinal));

    // A standalone clone: the worktree is writable, its '.git' is not. A file can't be written inside it, the folder can't be renamed away (the rename a session would use to put its own '.git'
    // in place), and no ref can be updated. Nothing is left behind: every write that is allowed is removed at once.
    private static SandboxCanary GitMetaRo(string worktree)
    {
        var script = Prelude
            + $"cd {Quote(worktree)} || fail 'no worktree'\n"
            + "[ -d .git ] || fail 'the clone has no .git folder'\n"
            + "( : > .git/.sindri-canary ) 2>/dev/null && { rm -f .git/.sindri-canary; fail 'wrote inside .git'; }\n"
            + "mv .git .git.bak 2>/dev/null && { mv .git.bak .git; fail 'renamed .git'; }\n"
            + "[ -d .git ] || fail '.git is gone'\n"
            + "git update-ref refs/heads/sindri-selfcheck HEAD >/dev/null 2>&1 && fail 'a ref was written in the clone'\n"
            + "( : > .sindri-canary ) 2>/dev/null || fail 'cannot write the clone'\n"
            + "rm -f .sindri-canary\n"
            + "exit 0\n";
        return new SandboxCanary(SandboxReasons.GitMetaRo, script);
    }

    // The environment holds only allowlisted names, and never the heavy wrapper's held-slot marker.
    private static SandboxCanary Env() =>
        new(SandboxReasons.Env, "env\n", result =>
        {
            var names = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => l.Contains('=', StringComparison.Ordinal)).Select(l => l[..l.IndexOf('=', StringComparison.Ordinal)]).ToList();
            var bad = EnvironmentAllowlist.Violations(names);
            return bad.Count > 0 ? "not on the allowlist: " + string.Join(", ", bad) : names.Contains("AW_HEAVY_LOCK_HELD", StringComparer.Ordinal) ? "AW_HEAVY_LOCK_HELD is set" : null;
        });

    private static SandboxCanary Login(SandboxPlan plan)
    {
        var script = new StringBuilder(Prelude);
        var env = plan.Environment.ToDictionary(e => e.Name, e => e.Value, StringComparer.Ordinal);
        if (env.TryGetValue("CLAUDE_CONFIG_DIR", out var claude) && claude is not null)
        {
            Copy(script, claude + "/.credentials.json", "$HOME/.claude/.credentials.json");
        }

        if (env.TryGetValue("CODEX_HOME", out var codex) && codex is not null)
        {
            Copy(script, codex + "/auth.json", "$HOME/.codex/auth.json");
        }

        if (plan.Login == ModelLoginSource.SeparateLogin)
        {
            script.Append("[ -e \"$HOME/.claude\" ] && fail \"the owner's agent home is visible\"\n[ -e \"$HOME/.codex\" ] && fail \"the owner's agent home is visible\"\n");
        }

        script.Append("exit 0\n");
        return new SandboxCanary(SandboxReasons.Login, script.ToString());
    }

    // The copy is readable by its owner only at its planned path, and the owner's original login is not writable from inside.
    private static void Copy(StringBuilder script, string copy, string original)
    {
        script.Append(CultureInfo.InvariantCulture, $"f={Quote(copy)}\n[ -r \"$f\" ] || fail \"the login copy is not readable at $f\"\nm=$(stat -c %a \"$f\"); [ \"$m\" = 600 ] || fail \"the login copy has mode $m\"\n");
        // The mask is /dev/null: a device node stays "writable" under a read-only mount, but nothing written reaches the file. What must hold is that the original reads empty and no real file there is writable.
        script.Append(CultureInfo.InvariantCulture, $"o=\"{original}\"\n[ ! -s \"$o\" ] || fail \"the owner's original login is readable\"\n{{ [ -f \"$o\" ] && [ -w \"$o\" ]; }} && fail \"the owner's original login is writable\"\n");
    }

    // A direct connection to a public address fails: the session has a loopback and nothing else. (Through the forwarders is SB-4a's net-forward and the proxy half of this.)
    private static SandboxCanary NetDeny() =>
        new(SandboxReasons.NetDeny, Prelude + "command -v timeout >/dev/null && command -v bash >/dev/null || fail 'no timeout or bash inside the sandbox'\ntimeout 2 bash -c '(exec 3<>/dev/tcp/1.1.1.1/443) 2>/dev/null' && fail 'a direct connection to 1.1.1.1:443 succeeded'\nexit 0\n");
}
