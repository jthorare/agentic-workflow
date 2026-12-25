namespace Aw.Sindri.Core.Sessions;

/// <summary>Live and today spend totals for the Agents page header (#3025); each is null when unknown.</summary>
/// <param name="Live">Sum over the live sessions with known usage, or null.</param>
/// <param name="Today">Sum over the local day from the cached spend readers, or null.</param>
public sealed record SessionSpendTotals(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SessionSpend? Live,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SessionSpend? Today);
