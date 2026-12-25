namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>Tokens, priced USD and optional context % (#3025); context % is null when unknown.</summary>
/// <param name="Usd">Priced USD.</param>
/// <param name="Tokens">Total tokens.</param>
/// <param name="Basis">'price-table' or 'tokens-only'.</param>
/// <param name="ContextPercent">Context window %, or null when unknown.</param>
internal sealed record SessionSpendView(decimal Usd, long Tokens, string Basis, int? ContextPercent = null);
