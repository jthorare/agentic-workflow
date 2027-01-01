using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Opt-in budget skip gate matching 'aw_hook_cost_skip' in 'config/lib/hook-cost.sh':
/// skips only advisory hooks with a valid session ID and a regular (non-symlink) 'meta/hook-costs/over/&lt;sid&gt;.&lt;hook&gt;'
/// file whose first line is 'enforce skip'.
/// </summary>
internal sealed class HookBudgetGate(HooksSettings settings, IHookCostRecorder costs, IFailOpenLogWriter failOpen) : IHookBudgetGate
{
    private readonly HooksSettings _settings = settings;
    private readonly IHookCostRecorder _costs = costs;
    private readonly IFailOpenLogWriter _failOpen = failOpen;

    public bool ShouldSkip(HookBudgetCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        var hook = check.Hook.StartsWith("aw:", StringComparison.Ordinal) ? check.Hook[3..] : check.Hook;
        if (!HookBudgetPolicy.IsAdvisory(hook)
            || _settings.SkipDisabled
            || _settings.CostsDisabled
            || check.SessionId is not { } sid)
        {
            return false;
        }

        var overDir = _settings.BudgetOverDirectory();
        if (string.IsNullOrEmpty(overDir))
        {
            return false;
        }

        var flagPath = Path.Combine(overDir, $"{sid.Value}.{hook}");
        var firstLine = SafeRegularFile.ReadFirstLineIfRegular(flagPath);
        if (!string.Equals(firstLine, "enforce skip", StringComparison.Ordinal))
        {
            return false;
        }

        _costs.Record(new HookCostEntry
        {
            Hook = hook,
            EventName = check.EventName,
            SessionId = sid,
            Provider = check.Provider,
            ExitCode = 0,
            ElapsedMicroseconds = 0,
            OutputBytes = 0,
            ErrorBytes = 0,
            CallTag = check.CallTag,
            Skipped = true,
        });
        _failOpen.Write(new FailOpenRecord(hook, FailOpenCauses.BudgetSkip, check.Provider, check.CallTag));
        return true;
    }
}
