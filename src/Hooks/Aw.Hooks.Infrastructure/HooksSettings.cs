using System.Globalization;

namespace Aw.Hooks.Infrastructure;

/// <summary>Environment-derived settings for 'Aw.Hooks.Infrastructure'.</summary>
internal sealed class HooksSettings
{
    internal const long DefaultFailOpenMaxBytes = 1_048_576;
    internal const long DefaultCostMaxBytes = 4_194_304;

    private readonly Func<string, string?> _env;

    internal HooksSettings(Func<string, string?> env)
    {
        _env = env;
    }

    internal string? Get(string name) => _env(name);

    internal string? StateRoot()
    {
        var state = _env("AW_STATE_DIR");
        if (!string.IsNullOrEmpty(state))
        {
            return state;
        }

        var home = _env("HOME");
        return !string.IsNullOrEmpty(home) ? Path.Combine(home, ".agentic-workflow") : null;
    }

    internal string? LogDirectory()
    {
        var logDir = _env("AW_LOG_DIR");
        if (!string.IsNullOrEmpty(logDir))
        {
            return logDir;
        }

        var stateRoot = StateRoot();
        return stateRoot is not null ? Path.Combine(stateRoot, "logs") : null;
    }

    internal string? HookCostsDirectory()
    {
        var stateRoot = StateRoot();
        return stateRoot is not null ? Path.Combine(stateRoot, "hook-costs") : null;
    }

    internal string? BudgetOverDirectory()
    {
        var stateRoot = StateRoot();
        return stateRoot is not null ? Path.Combine(stateRoot, "meta", "hook-costs", "over") : null;
    }

    internal string? InstalledHooksDirectory()
    {
        var explicitDir = _env("AW_HOOKS_DIR");
        if (!string.IsNullOrEmpty(explicitDir))
        {
            return explicitDir;
        }

        var stateRoot = StateRoot();
        return stateRoot is not null ? Path.Combine(stateRoot, "hooks") : null;
    }

    internal string? CaptureDirectory() => _env("AW_HOOK_CAPTURE_DIR");

    internal bool CostsDisabled =>
        !string.IsNullOrEmpty(_env("AW_JUDGE_CHILD"))
        || string.Equals(_env("AW_HOOK_COST_DISABLE"), "1", StringComparison.Ordinal);

    internal bool SkipDisabled =>
        string.Equals(_env("AW_HOOK_SKIP_DISABLE"), "1", StringComparison.Ordinal);

    internal long FailOpenMaxBytes => ParsePositiveLong(_env("AW_FAILOPEN_MAX_BYTES"), DefaultFailOpenMaxBytes);

    internal long CostMaxBytes => ParsePositiveLong(_env("AW_HOOK_COST_MAX_BYTES"), DefaultCostMaxBytes);

    private static long ParsePositiveLong(string? text, long fallback) =>
        long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : fallback;
}
