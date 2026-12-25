namespace Aw.Sindri.Core.Sessions;

/// <summary>Tokens, priced USD and optional context % for one session or a total (#3025); context % stays null when unknown.</summary>
/// <param name="Usd">Priced USD; models outside the price table add nothing here.</param>
/// <param name="Tokens">Total tokens counted.</param>
/// <param name="Basis">'price-table' when every model is priced, else 'tokens-only'.</param>
/// <param name="ContextPercent">Context window % (0..100), or null when unknown.</param>
public sealed record SessionSpend(
    decimal Usd,
    long Tokens,
    string Basis,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? ContextPercent = null);
