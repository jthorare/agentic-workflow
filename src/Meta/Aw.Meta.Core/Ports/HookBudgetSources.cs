namespace Aw.Meta.Core.Ports;

/// <summary>The three places a hook budget comes from, unparsed. The first that sets a value decides: the environment, the box's file, the defaults.</summary>
/// <param name="Overrides">The AW_HOOK_BUDGET_* variables that are set, by name.</param>
/// <param name="Box">The text of the box's file ($AW_STATE_DIR/policy/hook-budgets.json); null when there is none.</param>
/// <param name="Defaults">The text of the checked-in defaults (config/policy/hook-budgets.json, built into the binary); null when unknown.</param>
/// <param name="BoxPath">Where the box's file lives, for the notices.</param>
public sealed record HookBudgetSources(IReadOnlyDictionary<string, string> Overrides, string? Box, string? Defaults, string BoxPath);
