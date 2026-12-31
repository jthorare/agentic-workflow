using System.Globalization;
using System.Text;

namespace Aw.Hooks.Core.Model;

/// <summary>
/// Allowlisted zero-payload cause tokens for 'logs/failopen.log' (frozen contract, spec §4c).
/// Any unrecognized cause is mapped to <see cref="Unknown"/> so raw payload text can never leak into the log.
/// </summary>
public static class FailOpenCauses
{
    /// <summary>Empty stdin payload.</summary>
    public const string EmptyInput = "empty-input";

    /// <summary>Stdin could not be parsed as a JSON object.</summary>
    public const string InputUnparsable = "input-unparsable";

    /// <summary>Normalized payload could not be constructed.</summary>
    public const string PayloadUnparsable = "payload-unparsable";

    /// <summary>JSON input exceeded the maximum nesting depth.</summary>
    public const string PayloadTooDeep = "payload-too-deep";

    /// <summary>Provider result could not be serialized.</summary>
    public const string ResultUnparsable = "result-unparsable";

    /// <summary>Missing or invalid CLI arguments.</summary>
    public const string ArgsInvalid = "args-invalid";

    /// <summary>Target hook script does not exist.</summary>
    public const string HookScriptMissing = "hook-script-missing";

    /// <summary>Target hook script resolves outside the installed hooks directory.</summary>
    public const string ScriptOutsideHooksDir = "script-outside-hooks-dir";

    /// <summary>An internal handler threw an unhandled exception.</summary>
    public const string HandlerFault = "handler-fault";

    /// <summary>The host signalled an active hook.</summary>
    public const string HostTerm = "host-term";

    /// <summary>A hook watchdog terminated the call.</summary>
    public const string Timeout = "timeout";

    /// <summary>An advisory hook was skipped because its session budget is over limit.</summary>
    public const string BudgetSkip = "budget-skip";

    /// <summary>Stdin stream failed while reading.</summary>
    public const string StdinUnreadable = "stdin-unreadable";

    /// <summary>Required field missing from an otherwise valid JSON object.</summary>
    public const string FieldMissing = "field-missing";

    /// <summary>Fallback when an unrecognized cause token is supplied.</summary>
    public const string Unknown = "unknown";

    private static readonly HashSet<string> _allowed = new(StringComparer.Ordinal)
    {
        EmptyInput, InputUnparsable, PayloadUnparsable, PayloadTooDeep, ResultUnparsable,
        ArgsInvalid, HookScriptMissing, ScriptOutsideHooksDir, HandlerFault, Timeout, HostTerm,
        BudgetSkip, StdinUnreadable, FieldMissing, Unknown,
        "id-invalid", "launch-id-invalid", "lane-name-invalid", "write-failed", "state-write",
        "state-unreadable", "no-catalog", "session-id-missing", "session-state-unreadable",
        "problem-sync-not-run", "problem-sync-gave-up-not-run", "problem-sync-marker-stuck",
        "transcript-unreadable", "no-assistant-line", "transcript-line-unparsable",
        "outbox-broken-line", "outbox-unreadable", "outbox-unwritable", "outbox-lock-timeout",
        "judge-missing", "jev-unavailable", "judge-output-unparsable", "judge-decision-missing", "judge-decision-unknown",
    };

    private static readonly HashSet<string> _exitPrefixes = new(StringComparer.Ordinal)
    {
        "problem-sync-exit", "problem-sync-gave-up-exit",
        "hook-exit", "judge-exit", "meta-exit", "board-line-exit", "role-set-exit",
        "inbox-exit", "lane-reply-exit", "lane-stop-check-exit", "lane-inbox-exit", "judge-brief-exit", "judge-ask-check-exit",
    };

    /// <summary>Formats a non-zero non-blocking hook exit cause ('hook-exit-&lt;N&gt;').</summary>
    /// <param name="exitCode">The raw exit code.</param>
    /// <returns>A sanitized cause word.</returns>
    public static string HookExit(int exitCode) =>
        string.Create(CultureInfo.InvariantCulture, $"hook-exit-{Math.Clamp(exitCode, 0, 255)}");

    /// <summary>Validates <paramref name="cause"/> against the zero-payload allowlist.</summary>
    /// <param name="cause">The candidate cause.</param>
    /// <returns>The allowlisted cause word, or <see cref="Unknown"/>.</returns>
    public static string Sanitize(string? cause)
    {
        if (string.IsNullOrEmpty(cause))
        {
            return Unknown;
        }

        if (_allowed.Contains(cause))
        {
            return cause;
        }

        var suffix = MetaSuffix(cause);
        cause = cause[..^suffix.Length];
        var split = cause.LastIndexOf('-');
        if (split > 0 && _exitPrefixes.Contains(cause[..split])
            && int.TryParse(cause.AsSpan(split + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var code)
            && code is >= 0 and <= 255)
        {
            return cause[..split] + "-" + code.ToString(CultureInfo.InvariantCulture) + suffix;
        }

        return Unknown;
    }

    private static string MetaSuffix(string cause)
    {
        const int length = 12; // -AW-META-NNN
        return cause.Length > length && cause.StartsWith("lane-", StringComparison.Ordinal)
            && cause.AsSpan(^length).StartsWith("-AW-META-", StringComparison.Ordinal)
            && cause.AsSpan(^3).IndexOfAnyExceptInRange('0', '9') < 0
            ? cause[^length..] : "";
    }

    /// <summary>Reduces a hook or provider label to '[A-Za-z0-9._:-]' with a length cap.</summary>
    /// <param name="value">The raw label.</param>
    /// <param name="maxLength">Maximum length.</param>
    /// <param name="fallback">Fallback when empty.</param>
    /// <returns>The sanitized label.</returns>
    public static string SanitizeToken(string? value, int maxLength, string fallback)
    {
        if (string.IsNullOrEmpty(value))
        {
            return fallback;
        }

        var limit = Math.Min(value.Length, maxLength);
        var sb = new StringBuilder(limit);
        for (var i = 0; i < limit; i++)
        {
            var c = value[i];
            sb.Append(IsTokenChar(c) ? c : '_');
        }

        return sb.Length > 0 ? sb.ToString() : fallback;
    }

    private static bool IsTokenChar(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-';
}
