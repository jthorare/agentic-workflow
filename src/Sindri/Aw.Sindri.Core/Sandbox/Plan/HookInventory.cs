namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>The closed inventory of the hooks that run in a session and the state paths they need (sandbox spec §3.1).</summary>
public static class HookInventory
{
    /// <summary>The dispatcher drops the same handlers as the script filter, even for an explicit selection.</summary>
    internal static string NativeExclusions => string.Join(',', Scripts
        .Where(static s => s.Treatment == HookTreatment.Drop)
        .Select(static s => s.Name).Order(StringComparer.Ordinal));

    /// <summary>The state-directory exceptions, taken from the installed hooks (config/hooks, lib/failopen.sh, the judge wrapper and bin-r1b/heavy).</summary>
    public static IReadOnlyList<StatePathEntry> StatePaths { get; } =
    [
        new("judge", StatePathKind.ReadWrite, "done-gate, external-write-guard, turn-origin, send-gate, outbox-flush, record-teammate-name, subagent-start-map, judge: decisions.sqlite with its -wal and -shm, sessions, outbox, teammate names"),
        new("judge/config.json", StatePathKind.ReadOnly, "judge: the configuration stays the owner's"),
        new("logs", StatePathKind.PerLaunchDir, "lib/failopen.sh appends failopen.log; the launcher reads the per-launch log into the run's denial summary"),
        new("probe", StatePathKind.PerLaunchDir, "probe-log writes the hook-input probe"),
        new("digests", StatePathKind.PerLaunchDir, "context-guard writes digests; a Step can't read other sessions' excerpts"),
        new("context-guard", StatePathKind.ReadOnly, "context-guard reads its configuration"),
        new("context-guard/state", StatePathKind.ReadWrite, "context-guard writes per-session state"),
        new("teams", StatePathKind.Absent, "git-context and context-guard only check for a team's handoff note: a Step leads no team and reads no notes"),
        new("retry-guard", StatePathKind.PerLaunchDir, "retry-record writes, and retry-gate reads, the session's failed calls; a Step starts with none"),
        new("problem-feed", StatePathKind.PerLaunchDir, "context-guard (lib/problem-feed.sh) writes, and meta-stop-gate and turn-origin read, a producer's problems per session; a Step starts with none"),
        new("duplicate-script", StatePathKind.PerLaunchDir, "dup-script-gate (lib/dup-script.sh) records its matches and exceptions per session"),
        new("fleet", StatePathKind.ReadWrite, "fleet-state writes this session's state file for Sindri's session collector"),
        new("locks", StatePathKind.ReadWrite, "heavy: mkdir mutexes, heavy-job.lock and heavy-session"),
        new("heavy-slots-cap", StatePathKind.ReadOnly, "heavy reads the box-wide cap"),
        new("heavy-meta-reserve", StatePathKind.ReadOnly, "heavy reads the meta reserve"),
        new("heavy-light-cap", StatePathKind.ReadOnly, "heavy --light reads the box-wide light-slot cap (lib/heavy-config.sh)"),
        new("heavy-registry.json", StatePathKind.ReadOnly, "heavy reads the per-class parallelism registry (lib/heavy-config.sh)"),
        new("policy", StatePathKind.ReadOnly, "dup-script reads the owner's per-box policy switches (lib/policy.sh)"),
        new("bin-r1b", StatePathKind.ReadOnly, "the heavy wrapper"),
        new("hooks", StatePathKind.ReadOnly, "Codex, Cursor and Antigravity owner-installed hook scripts and adapters"),
        new("meta", StatePathKind.Absent, "meta-outbox, meta-stop-gate and meta-lane-gate do nothing without it, by design"),
        new("bin/aw-meta", StatePathKind.Absent, "meta hooks exit at once when aw-meta is not executable"),
        new("bin/cs/current/aw-evolution", StatePathKind.Absent, "evolution-agy exits at once when the aw-evolution worker is missing, by design: a Step records no Evolution samples"),
        new("hook-costs", StatePathKind.Absent, "hook-run (lib/hook-cost.sh) and lib/failopen.sh write nothing without it, by design: a Step keeps no hook cost records, so the watchdog marker hook-costs/wd/<call> that done-gate, prompt-sort, sindri-tasks and sindri-nudge leave on a timeout is skipped too"),
        new("sindri-app", StatePathKind.Absent, "sindri-tasks exits at once in a Step (AW_SINDRI_CHILD), and Sindri's home there is an empty tmpfs, so no fix-tasks are read"),
    ];

    /// <summary>
    /// Every owner hook a session would run, with its treatment (owner, 2026-10-18): keep is the default; a hook is dropped only when it answers
    /// 'allow' in a way that bypasses 'dontAsk', and a hook that rewrites commands is kept with its rewritten forms denied too.
    /// <see cref="HookPermissionPolicy"/> applies it; a hook missing here is kept and noted in the plan.
    /// </summary>
    public static IReadOnlyList<HookScript> Scripts { get; } =
    [
        Keep("block-destructive", "PreToolUse Bash", "denies only (exit 2): a guard that tightens"),
        Keep("block-push-main", "PreToolUse Bash", "denies only (exit 2): a guard that tightens"),
        Keep("block-worktree-add", "PreToolUse Bash|EnterWorktree|Agent", "denies only (exit 2): a guard that tightens"),
        Keep("context-guard", "PostToolUse *", "adds context and writes digests; answers nothing"),
        Keep("detect-secrets", "PreToolUse Bash", "denies only (exit 2): a guard that tightens"),
        Keep("done-gate", "Stop", "blocks a stop (exit 2) until the brief's proof is shown; answers no permission"),
        Keep("done-gate-annotate", "PostToolUse Agent", "annotates the result; never blocks or answers"),
        Keep("dup-script-gate", "PreToolUse Bash|Write", "points at a catalog helper as context (advisory) or denies a duplicate script (exit 2, block mode): a guard that tightens; answers no permission"),
        Keep("evolution-agy", "PostToolUse run_command (Antigravity)", "runs the python aw-evolution worker to record a sample; never blocks, prints nothing, answers nothing"),
        new("external-write-guard", Hook("external-write-guard"), "PreToolUse *", AnswersPermissions: true, RewritesInput: false, HookTreatment.Drop,
            "answers 'allow' to every tool call it doesn't match, so with it every tool would pass 'dontAsk'; its external writes stay refused by the deny rule 'gh:*' and by 'dontAsk' for tools outside the Step's list"),
        Keep("fleet-state", "SessionStart, UserPromptSubmit, PreToolUse, PostToolUse, Notification, Stop, SessionEnd", "writes this session's state file for Sindri's session collector; answers nothing"),
        Keep("git-context", "SessionStart", "prints git context; answers nothing"),
        Keep("heavy-nudge", "PreToolUse Bash",
            "advises wrapping dotnet build/test, xcodebuild, ios-sim and playwright commands with heavy and honoring the -m cap; never blocks or answers"),
        Keep("hook-run", "in front of each wrapped hook (Claude Code)", "the cost wrapper: runs the wrapped hook, passes its output and exit code through unchanged and appends one cost record; answers nothing itself"),
        Keep("judge-health", "SessionStart", "warns when the judge is degraded; answers nothing"),
        Keep("meta-board-line", "UserPromptSubmit, PostToolUse", "acts only in a Meta lane (does nothing in a Sindri launch); prints the team board line as context; answers nothing"),
        Keep("meta-lane-gate", "UserPromptSubmit, SessionStart, PostToolUse, Stop (Codex and Cursor lanes)", "acts only in a Meta lane (does nothing in a Sindri launch); blocks a stop, answers no permission"),
        Keep("meta-outbox", "PostToolUse SendMessage", "records sent messages for the meta; answers nothing"),
        Keep("meta-stop-gate", "Stop", "blocks only the registered meta's stop; answers no permission"),
        Keep("outbox-flush", "Stop, TeammateIdle", "holds a sender with unsent messages for one round (exit 2); answers no permission"),
        Keep("probe-log", "every event, while the probe is on", "logs the hook input; prints nothing"),
        Keep("prompt-sort", "UserPromptSubmit", "may print a scaffold note; answers nothing"),
        new("record-teammate-name", Hook("record-teammate-name"), "PreToolUse Agent", AnswersPermissions: true, RewritesInput: false, HookTreatment.Drop,
            "always answers 'allow' to Agent, so every dispatch would pass 'dontAsk'; without it subagent-start-map uses its dispatch-order fallback"),
        Keep("retry-gate", "PreToolUse *", "denies a call that already failed while its cause stands (exit 2) or adds advice: a guard that tightens; answers no permission"),
        Keep("retry-record", "PostToolUse *, PostToolUseFailure *", "records and clears the session's failed calls; prints nothing, answers nothing"),
        new("rtk-rewrite", Hook("rtk-rewrite"), "PreToolUse Bash", AnswersPermissions: true, RewritesInput: true, HookTreatment.KeepDenyRewrites,
            "rewrites commands to their 'rtk' form for token savings (the owner keeps it); every denied command is also denied in its 'rtk' form, so 'git push' can't pass as 'rtk git push'",
            RewritePrefix: "rtk "),
        new("scope-gate", Hook("scope-gate"), "PreToolUse Agent", AnswersPermissions: true, RewritesInput: false, HookTreatment.Drop,
            "answers 'allow' to an Agent dispatch with a good brief, so dispatches would pass 'dontAsk'"),
        new("send-gate", Hook("send-gate"), "PreToolUse SendMessage", AnswersPermissions: true, RewritesInput: true, HookTreatment.Drop,
            "answers 'allow' to SendMessage (and rewrites the message), so messages would pass 'dontAsk'"),
        Keep("session-id-report", "SessionStart (Codex and Cursor)", "reports the session id to Sindri's launcher; answers nothing"),
        Keep("sindri-nudge", "SessionStart", "prints a reminder; answers nothing"),
        Keep("sindri-tasks", "UserPromptSubmit", "prints the open fix tasks of the session's head once each; silent in a Step; answers nothing"),
        Keep("subagent-start-map", "SubagentStart", "maps a subagent to its brief; answers nothing"),
        Keep("trait-check", "PostToolUse Edit/Write, Stop", "feeds trait violations back (exit 2) or blocks a stop once; answers no permission"),
        Keep("turn-origin", "UserPromptSubmit", "marks the turn's origin; answers nothing"),
        new("winch", "config/settings.json", "PreToolUse *, Stop (native)", AnswersPermissions: false, RewritesInput: false, HookTreatment.Keep,
            "asks the owner's terminal to redraw; answers nothing"),
    ];

    private static HookScript Keep(string name, string events, string why) =>
        new(name, Hook(name), events, AnswersPermissions: false, RewritesInput: false, HookTreatment.Keep, why);

    private static string Hook(string name) => "config/hooks/" + name + ".sh";

    /// <summary>The inventory entry for a hook, or null when the inventory doesn't list it.</summary>
    /// <param name="name">The hook's name.</param>
    /// <returns>The entry.</returns>
    public static HookScript? Find(string name) => Scripts.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal));
}
