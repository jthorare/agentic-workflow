using System.Globalization;
using System.Text.Json;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.HookCosts;

/// <summary>
/// The budgets in force. For one hook and key the first place that sets a value decides: the environment variable, the box's file
/// (its hook entry, then its default), the checked-in defaults (hook entry, then default). 0 means no budget. A value that is no
/// whole number of 0 or more counts as not set, and so does a file that is not JSON. A hook's "enforce" setting comes from the
/// same three places (the variable, the box file's hook entry, the defaults' hook entry): "notice" unless one says "skip".
/// </summary>
internal sealed class HookBudgetTable
{
    // The Bash safety group: these hooks deny, so a budget breach may tell the owner and must never switch one off.
    private static readonly string[] _safety = ["block-destructive", "block-push-main", "block-worktree-add", "detect-secrets"];

    private const string EnforceKey = "enforce";
    private const string Skip = "skip";
    private const string Notice = "notice";

    private readonly IReadOnlyDictionary<string, string> _overrides;
    private readonly Tier _box;
    private readonly Tier _defaults;

    private HookBudgetTable(HookBudgetSources sources)
    {
        _overrides = sources.Overrides;
        _box = Tier.Parse(sources.Box);
        _defaults = Tier.Parse(sources.Defaults);
        BoxPath = sources.BoxPath;
    }

    /// <summary>Where the box's file lives.</summary>
    internal string BoxPath { get; }

    internal static HookBudgetTable From(HookBudgetSources sources) => new(sources);

    /// <summary>The budget of one hook and key; null when it has none.</summary>
    internal long? Limit(string hook, string key)
    {
        var found = _overrides.TryGetValue(HookBudgetKeys.Variable(hook, key), out var text) && long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var set)
            ? set
            : _box.Limit(hook, key) ?? _defaults.Limit(hook, key);
        return found is > 0 ? found : null;
    }

    /// <summary>Whether the hook is one that must always run: the safety group, or one a budget file lists under "mandatory".</summary>
    internal bool Mandatory(string hook) =>
        _safety.Contains(hook, StringComparer.Ordinal) || _box.Mandatory.Contains(hook) || _defaults.Mandatory.Contains(hook);

    /// <summary>The variable that sets one hook's enforce setting: AW_HOOK_BUDGET_&lt;HOOK&gt;_ENFORCE.</summary>
    internal static string EnforceVariable(string hook) => HookBudgetKeys.Variable(hook, EnforceKey);

    /// <summary>
    /// Whether the hooks' wrapper may skip the hook while it is over a budget: the hook's enforce setting is "skip", the checked-in
    /// defaults list it as advisory, and it is not one that must always run. The box file can't make a hook advisory.
    /// </summary>
    internal bool Skips(string hook) =>
        !Mandatory(hook) && _defaults.Advisory.Contains(hook) && (Setting(_overrides.GetValueOrDefault(EnforceVariable(hook))) ?? _box.Skip(hook) ?? _defaults.Skip(hook) ?? false);

    // "skip" is true, "notice" false, anything else is not set.
    private static bool? Setting(string? text) => text?.Trim() switch
    {
        Skip => true,
        Notice => false,
        _ => null,
    };

    private sealed record Tier(Dictionary<string, Dictionary<string, long>> Hooks, Dictionary<string, long> Default, HashSet<string> Mandatory, HashSet<string> Advisory, Dictionary<string, bool> Enforce)
    {
        internal bool? Skip(string hook) => Enforce.TryGetValue(hook, out var skip) ? skip : null;

        internal long? Limit(string hook, string key) =>
            Hooks.TryGetValue(hook, out var own) && own.TryGetValue(key, out var value) ? value : Default.TryGetValue(key, out var shared) ? shared : null;

        internal static Tier Parse(string? text)
        {
            var tier = new Tier(new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(StringComparer.Ordinal));
            if (string.IsNullOrWhiteSpace(text))
            {
                return tier;
            }

            try
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.ValueKind == JsonValueKind.Object ? tier with { Default = Limits(document.RootElement, "default"), Hooks = PerHook(document.RootElement), Mandatory = Names(document.RootElement, "mandatory"), Advisory = Names(document.RootElement, "advisory"), Enforce = Settings(document.RootElement) } : tier;
            }
            catch (JsonException)
            {
                return tier;
            }
        }

        private static Dictionary<string, Dictionary<string, long>> PerHook(JsonElement root)
        {
            var hooks = new Dictionary<string, Dictionary<string, long>>(StringComparer.Ordinal);
            if (root.TryGetProperty("hooks", out var all) && all.ValueKind == JsonValueKind.Object)
            {
                foreach (var hook in all.EnumerateObject())
                {
                    hooks[hook.Name] = Limits(all, hook.Name);
                }
            }

            return hooks;
        }

        private static Dictionary<string, long> Limits(JsonElement parent, string property)
        {
            var limits = new Dictionary<string, long>(StringComparer.Ordinal);
            if (parent.TryGetProperty(property, out var entry) && entry.ValueKind == JsonValueKind.Object)
            {
                foreach (var key in HookBudgetKeys.All)
                {
                    if (entry.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var limit) && limit >= 0)
                    {
                        limits[key] = limit;
                    }
                }
            }

            return limits;
        }

        // hooks.<hook>.enforce, for the hooks whose entry says "skip" or "notice".
        private static Dictionary<string, bool> Settings(JsonElement root)
        {
            var settings = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (root.TryGetProperty("hooks", out var all) && all.ValueKind == JsonValueKind.Object)
            {
                foreach (var hook in all.EnumerateObject())
                {
                    if (hook.Value.ValueKind == JsonValueKind.Object && hook.Value.TryGetProperty(EnforceKey, out var value) && value.ValueKind == JsonValueKind.String && Setting(value.GetString()) is { } skip)
                    {
                        settings[hook.Name] = skip;
                    }
                }
            }

            return settings;
        }

        private static HashSet<string> Names(JsonElement root, string property) =>
            root.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
                ? new(list.EnumerateArray().Where(static e => e.ValueKind == JsonValueKind.String).Select(static e => e.GetString() ?? string.Empty), StringComparer.Ordinal)
                : new(StringComparer.Ordinal);
    }
}
