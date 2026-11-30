using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IHookBudgetStore: the one fake, kept honest by HookBudgetStoreContract.</summary>
public sealed class InMemoryHookBudgetStore : IHookBudgetStore
{
    /// <summary>Where the fake says the box's budget file lives.</summary>
    public const string BoxPath = "/state/policy/hook-budgets.json";

    /// <summary>The environment variables that are set.</summary>
    public IDictionary<string, string> Environment { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The text of the box's budget file; null for none.</summary>
    public string? Box { get; set; }

    /// <summary>The text of the checked-in defaults; null for none.</summary>
    public string? Defaults { get; set; }

    /// <summary>The kept state; null before the first save.</summary>
    public string? Kept { get; private set; }

    /// <summary>The flags that exist now.</summary>
    public IReadOnlyList<HookOverFlag> Flags { get; private set; } = [];

    /// <summary>How often the state was saved.</summary>
    public int Saves { get; private set; }

    /// <inheritdoc />
    public ValueTask<Result<HookBudgetSources>> Sources(IReadOnlyList<string> variables, CancellationToken cancellationToken) =>
        Done.Of(new HookBudgetSources(
            variables.Where(v => Environment.TryGetValue(v, out var value) && value.Length > 0).ToDictionary(static v => v, v => Environment[v], StringComparer.Ordinal),
            Box,
            Defaults,
            BoxPath));

    /// <inheritdoc />
    public ValueTask<Result<string?>> State(CancellationToken cancellationToken) => Done.Of(Kept);

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Save(string state, IReadOnlyList<HookOverFlag> flags, CancellationToken cancellationToken)
    {
        Kept = state;
        Flags = [.. flags];
        Saves++;
        return Done.Unit();
    }
}
