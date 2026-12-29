namespace Aw.Sindri.Core.Launch;

/// <summary>The effort levels an agent's CLI documents when its model list does not report them (issue 5696).</summary>
public static class EffortLevels
{
    /// <summary>Claude Code ('claude --help'): low, medium, high, xhigh, max.</summary>
    public static IReadOnlyList<string> Claude { get; } = ["low", "medium", "high", "xhigh", "max"];

    /// <summary>Antigravity ('agy --help'): none, low, medium, high, xhigh, max.</summary>
    public static IReadOnlyList<string> Antigravity { get; } = ["none", "low", "medium", "high", "xhigh", "max"];

    /// <summary>The fixed effort levels for <paramref name="form"/>, or empty when the agent discovers its own or takes none.</summary>
    /// <param name="form">The entry's model form.</param>
    /// <returns>The fixed effort levels, or empty.</returns>
    public static IReadOnlyList<string> ForForm(ModelForm form) => form switch
    {
        ModelForm.ClaudeFlag => Claude,
        ModelForm.Antigravity => Antigravity,
        ModelForm.CodexFlag or ModelForm.CursorFlag or ModelForm.None or _ => [],
    };

    /// <summary>True when <paramref name="effort"/> is a non-empty trimmed token with no leading '-', whitespace, control characters, quotes or backslashes.</summary>
    /// <param name="effort">The candidate effort level.</param>
    /// <returns>True when the token is safe to validate and pass on argv.</returns>
    public static bool IsValidToken(string effort) =>
        !string.IsNullOrWhiteSpace(effort)
        && string.Equals(effort, effort.Trim(), StringComparison.Ordinal)
        && !effort.StartsWith('-')
        && !effort.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\\');
}
