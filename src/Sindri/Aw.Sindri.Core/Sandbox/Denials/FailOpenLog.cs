using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Sandbox.Denials;

/// <summary>Reads the per-launch failopen.log (sandbox spec §3.1, §3.6): each HOOK-FAILOPEN line is a hook that let a call through because it broke. A line with the cause budget-skip is left out: the hook did not break, the owner's setting skipped it.</summary>
public static class FailOpenLog
{
    private const int MaxHookChars = 80;

    // The cause the hooks' budget skip writes (docs/hooks/hook-costs.md): the owner's setting skipped the hook, so it did not fail.
    private const string BudgetSkip = "budget-skip";

    /// <summary>Reads the lines of the log.</summary>
    /// <param name="lines">The log lines; bad lines are skipped.</param>
    /// <returns>One observation per line, targeting the hook name.</returns>
    public static IReadOnlyList<DenialObservation> Read(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        List<DenialObservation> result = [];
        var seen = 0;
        foreach (var line in lines)
        {
            if (++seen > TranscriptText.MaxLines || result.Count >= TranscriptText.MaxObservations)
            {
                break;
            }

            using var doc = TranscriptText.Parse(line);
            if (doc is not null && Hook(doc.RootElement) is { } hook)
            {
                result.Add(new DenialObservation(DenialKind.Policy, hook, DenialRules.HookFailOpen));
            }
        }

        return result;
    }

    // The hook of a HOOK-FAILOPEN line that broke; null for any other line, a name the log should not hold, and a budget skip.
    private static string? Hook(System.Text.Json.JsonElement root)
    {
        if (TranscriptText.Str(root, "event") != "HOOK-FAILOPEN" || TranscriptText.Str(root, "hook") is not { Length: > 0 } hook || string.Equals(TranscriptText.Str(root, "cause"), BudgetSkip, StringComparison.Ordinal))
        {
            return null;
        }

        return hook.Length > MaxHookChars || !hook.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-') ? null : hook;
    }
}
