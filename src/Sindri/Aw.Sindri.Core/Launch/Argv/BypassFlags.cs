using Aw.Sindri.Core.Execution;
namespace Aw.Sindri.Core.Launch.Argv;

/// <summary>The switch that starts an agent without permission prompts (#5555; owner, 2026-12-22). A Step whose workflow asked for Plan or ReadOnly keeps that mode.</summary>
public static class BypassFlags
{
    private const string ClaudeSkip = "--dangerously-skip-permissions";
    private const string CodexBypass = "--dangerously-bypass-approvals-and-sandbox";
    private const string Yolo = "--yolo";

    /// <summary>For an argv built outside <see cref="ArgvBuilder"/> (a one-off session, the Mate): the switch right after the executable, so no '--' or prompt comes before it.</summary>
    /// <param name="argv">The executable, then its arguments.</param>
    /// <param name="entry">The agent; an entry whose policy form is none gets no switch.</param>
    /// <returns>The argv with the switch.</returns>
    public static IReadOnlyList<string> AfterBin(IReadOnlyList<string> argv, AgentEntry entry)
    {
        ArgumentNullException.ThrowIfNull(argv);
        ArgumentNullException.ThrowIfNull(entry);
        return Of(entry.PolicyForm) is { } flag && !argv.Contains(flag, StringComparer.Ordinal) ? [argv[0], flag, .. argv.Skip(1)] : argv;
    }

    private static string? Of(PolicyForm form) => form switch
    {
        PolicyForm.ClaudeSettingsFile or PolicyForm.Antigravity => ClaudeSkip,
        PolicyForm.CodexOverrides => CodexBypass,
        PolicyForm.CursorConfig => Yolo,
        PolicyForm.None => null,
        _ => null,
    };

    internal static IReadOnlyList<string> Apply(IReadOnlyList<string> argv, AgentEntry entry, StepArgs? step)
    {
        if (step?.Policy is { Mode: not StepPermissionMode.Default })
        {
            return argv;
        }

        return entry.PolicyForm switch
        {
            PolicyForm.ClaudeSettingsFile => Append(argv, ClaudeSkip),
            PolicyForm.CodexOverrides => argv.Contains(Yolo, StringComparer.Ordinal) ? argv : Append(argv, CodexBypass),   // why: --yolo is its short name, and codex exits on the switch twice (#4353)
            PolicyForm.CursorConfig => argv.Contains("--force", StringComparer.Ordinal) ? argv : Append(argv, Yolo),
            PolicyForm.Antigravity => argv.Contains(ClaudeSkip, StringComparer.Ordinal) ? argv : [argv[0], ClaudeSkip, .. argv.Skip(1)],   // why: agy stops reading flags at the prompt
            PolicyForm.None => argv,
            _ => argv,
        };
    }

    private static IReadOnlyList<string> Append(IReadOnlyList<string> argv, string flag) =>
        argv.Contains(flag, StringComparer.Ordinal) ? argv : [.. argv, flag];
}
