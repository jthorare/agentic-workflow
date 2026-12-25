using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>Turns usage facts Sindri already collects into per-session and header spend (#3025); never guesses unknown values.</summary>
internal static class SessionSpendRules
{
    private const string PriceTable = "price-table";
    private const string TokensOnly = "tokens-only";

    internal static SessionSpend? Of(IReadOnlyList<ModelTokens>? tokens) =>
        tokens is { Count: > 0 } ? From(Budgets.Spend(tokens)) : null;

    internal static SessionSpendTotals? Totals(IEnumerable<SessionSpend?> live, IEnumerable<AgentSpend> today)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(today);
        var (liveTotal, todayTotal) = (Sum(live), Sum(today.Select(From)));
        return liveTotal is null && todayTotal is null ? null : new SessionSpendTotals(liveTotal, todayTotal);
    }

    private static SessionSpend? From(AgentSpend spend) =>
        spend.Tokens <= 0 ? null : new SessionSpend(spend.Usd, spend.Tokens, spend.Basis == SpendBasis.PriceTable ? PriceTable : TokensOnly);

    private static SessionSpend? Sum(IEnumerable<SessionSpend?> items)
    {
        var (usd, tokens, tokensOnly) = (0m, 0L, false);
        foreach (var item in items)
        {
            if (item is { Tokens: > 0 })
            {
                usd += item.Usd;
                tokens += item.Tokens;
                tokensOnly |= !string.Equals(item.Basis, PriceTable, StringComparison.Ordinal);
            }
        }

        return tokens <= 0 ? null : new SessionSpend(usd, tokens, tokensOnly ? TokensOnly : PriceTable);
    }
}
