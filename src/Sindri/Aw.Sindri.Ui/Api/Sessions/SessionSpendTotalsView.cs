namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>Live and today spend totals for the Agents page header (#3025).</summary>
/// <param name="Live">Sum over live sessions, or null.</param>
/// <param name="Today">Sum over today, or null.</param>
internal sealed record SessionSpendTotalsView(SessionSpendView? Live, SessionSpendView? Today);
