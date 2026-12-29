using System.Globalization;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Launch.Argv;

/// <summary>
/// The arguments an unattended Step adds after the expanded open template (launcher L-17): the model id through the entry's <see cref="ModelForm"/> and the
/// policy through its <see cref="PolicyForm"/>. Pure; the 'claude-settings-file' file is written by the launcher, and this only names its path.
/// </summary>
public static class StepForms
{
    /// <summary>The form arguments for <paramref name="step"/>, in order: the model's, then the policy's.</summary>
    /// <param name="entry">The catalog entry.</param>
    /// <param name="step">What the Step asks for.</param>
    /// <param name="policyFilePath">Where the launcher writes the settings file, for the 'claude-settings-file' form; absolute.</param>
    /// <param name="workDir">The Step's worktree, absolute; the 'cursor-config' form names it as the CLI's workspace.</param>
    /// <returns>The arguments (none when the Step asks for neither), SND-LAUNCH-013 when the entry's form can't express what the Step asks for and nothing may start, SND-REQ-001 for an unusable value.</returns>
    public static Result<IReadOnlyList<string>> Arguments(AgentEntry entry, StepArgs step, string? policyFilePath, string? workDir = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(step);
        var model = step.Model is null ? Results.Success<IReadOnlyList<string>>([]) : Model(entry, step.Model);
        if (model.IsError)
        {
            return model.Error;
        }

        var policy = step.Policy is null ? Results.Success<IReadOnlyList<string>>([]) : Policy(entry, step.Policy, policyFilePath, workDir);
        return policy.IsError ? policy.Error : Results.Success<IReadOnlyList<string>>([.. model.Value, .. policy.Value]);
    }

    internal static Result<IReadOnlyList<string>> Model(AgentEntry entry, string model)
    {
        if (model.Length == 0 || model.StartsWith('-'))
        {
            return SindriErrors.RequestInvalid.With("the Step's model id is empty or starts with '-' (fix: pass the model's id)");
        }

        return entry.ModelForm switch
        {
            ModelForm.ClaudeFlag => Results.Success<IReadOnlyList<string>>(["--model", model]),
            ModelForm.CodexFlag => Results.Success<IReadOnlyList<string>>(["-m", model]),
            ModelForm.Antigravity or ModelForm.CursorFlag => Results.Success<IReadOnlyList<string>>(["--model", model]),
            ModelForm.None => Unsupported(entry, "model", "its model form is none"),
            _ => Unsupported(entry, "model", "its model form is unknown"),
        };
    }

    internal static Result<IReadOnlyList<string>> Effort(AgentEntry entry, string effort)
    {
        if (InvalidEffort(effort))
        {
            return SindriErrors.RequestInvalid.With("the effort level is empty, starts with '-', or holds invalid characters (fix: pass a listed effort level)");
        }

        return entry.ModelForm switch
        {
            ModelForm.ClaudeFlag => ListedEffort(EffortLevels.Claude, effort, entry),
            ModelForm.Antigravity => ListedEffort(EffortLevels.Antigravity, effort, entry),
            ModelForm.CodexFlag => Results.Success<IReadOnlyList<string>>(["-c", $"model_reasoning_effort={Toml(effort)}"]),
            ModelForm.CursorFlag => Unsupported(entry, "effort", "cursor-flag does not take an effort"),
            ModelForm.None => Unsupported(entry, "effort", "its model form is none"),
            _ => Unsupported(entry, "effort", "its model form is unknown"),
        };
    }

    private static bool InvalidEffort(string effort) =>
        string.IsNullOrWhiteSpace(effort)
        || !string.Equals(effort, effort.Trim(), StringComparison.Ordinal)
        || effort.StartsWith('-')
        || effort.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\\');

    private static Result<IReadOnlyList<string>> ListedEffort(IReadOnlyList<string> allowed, string effort, AgentEntry entry) =>
        allowed.Contains(effort, StringComparer.Ordinal)
            ? Results.Success<IReadOnlyList<string>>(["--effort", effort])
            : SindriErrors.RequestInvalid.With($"{entry.Id.Value} does not accept effort '{effort}' (fix: pass one of: {string.Join(", ", allowed)})");

    private static Result<IReadOnlyList<string>> Policy(AgentEntry entry, StepPolicy policy, string? settingsPath, string? workDir)
    {
        if (PolicyRefusal(entry, policy) is { } refused)
        {
            return refused;
        }

        return entry.PolicyForm switch
        {
            PolicyForm.ClaudeSettingsFile => settingsPath is { } path && Placeholders.IsAbsolute(path)
                ? Results.Success<IReadOnlyList<string>>(["--settings", path])
                : SindriErrors.RequestInvalid.With("a claude-settings-file policy needs the settings file's absolute path"),
            PolicyForm.CodexOverrides => policy.DeniedPaths is { Count: > 0 }
                ? Unsupported(entry, "policy", "codex-overrides can't deny reads of paths")
                : Results.Success(CodexOverrides(policy, trustHooks: policy.TurnMarkers)),
            PolicyForm.CursorConfig => workDir is not null && Placeholders.IsAbsolute(workDir)
                ? Results.Success<IReadOnlyList<string>>(CursorFlags(policy, workDir))
                : SindriErrors.RequestInvalid.With("a cursor-config policy needs the Step worktree's absolute path"),
            PolicyForm.Antigravity => AntigravityPolicy.Arguments(policy, workDir),
            PolicyForm.None => Unsupported(entry, "policy", "its policy form is none"),
            _ => Unsupported(entry, "policy", "its policy form is unknown"),
        };
    }

    private static Error? PolicyRefusal(AgentEntry entry, StepPolicy policy)
    {
        if (policy.WritablePath is { } writable && !Placeholders.IsAbsolute(writable))
        {
            return SindriErrors.RequestInvalid.With("the Step's writable path isn't absolute (fix: pass the Step directory's absolute path)");
        }

        return entry.PolicyForm is not (PolicyForm.ClaudeSettingsFile or PolicyForm.CursorConfig) && (policy.ReadOnlyPaths is { Count: > 0 } || policy.DeniedPaths is { Count: > 0 })
            ? Unsupported(entry, "policy", "its policy form can't deny a read or keep a path read-only (only claude-settings-file and cursor-config can)")
            : null;
    }

    /// <summary>The typed '-c key=value' overrides for codex. ReadOnly allows writes to the one path only; Plan allows none; Default leaves codex's own mode.</summary>
    private static IReadOnlyList<string> CodexOverrides(StepPolicy policy, bool trustHooks) =>
        trustHooks ? [.. CodexOverrides(policy), TrustFlag] : CodexOverrides(policy);

    // The Step's own turn hooks (the worktree's .codex/hooks.json) run without a persisted trust (skill flows S-0); they are ours, written by the launcher just before.
    private const string TrustFlag = "--dangerously-bypass-hook-trust";

    private static IReadOnlyList<string> CodexOverrides(StepPolicy policy) => policy.Mode switch
    {
        StepPermissionMode.Plan => ["-c", "sandbox_mode=\"read-only\""],
        StepPermissionMode.ReadOnly when policy.WritablePath is { } path =>
            ["-c", "sandbox_mode=\"workspace-write\"", "-c", $"sandbox_workspace_write.writable_roots=[{Toml(path)}]"],
        StepPermissionMode.ReadOnly => ["-c", "sandbox_mode=\"read-only\""],
        StepPermissionMode.Default => [],
        _ => [],
    };

    /// <summary>
    /// The flags for a headless, trusted cursor run (Cursor's own sandbox is on only for ReadOnly and Plan) in the Step's worktree; the rules go in the worktree's .cursor/cli.json (<c lang="text">CursorPolicyFile</c>). ReadOnly and Plan add
    /// '--mode plan'; Default leaves the CLI's mode. '--yolo' is added for a Default Step by <c lang="text">BypassFlags</c>.
    /// DRAFT (issue #1428): the Cursor behaviors this relies on are listed at <c lang="text">CursorPolicyFile.Render</c> and in docs/csharp/sindri-launcher.md.
    /// </summary>
    private static string[] CursorFlags(StepPolicy policy, string workDir)
    {
        var sandbox = policy.Mode == StepPermissionMode.Default ? "disabled" : "enabled";
        string[] flags = ["-p", "--trust", "--sandbox", sandbox, "--workspace", workDir];
        return policy.Mode == StepPermissionMode.Default ? flags : [.. flags, "--mode", "plan"];
    }

    private static string Toml(string value)
    {
        var text = new StringBuilder("\"");
        foreach (var c in value)
        {
            _ = c switch
            {
                '"' => text.Append("\\\""),
                '\\' => text.Append("\\\\"),
                < ' ' => text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)),
                _ => text.Append(c),
            };
        }

        return text.Append('"').ToString();
    }

    private static Error Unsupported(AgentEntry entry, string what, string why) =>
        SindriErrors.LaunchFormUnsupported.With($"{entry.Id.Value} can't take the Step's {what}: {why} (fix: choose an entry whose {what} form is supported)");
}
