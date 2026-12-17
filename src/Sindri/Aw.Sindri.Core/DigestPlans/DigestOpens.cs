using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>
/// What waits on the owner (issue 5255), read from the two lists the app shows: the open and snoozed Home rows and the needs-you rows. A decision Home took from a needs-you row is listed once.
/// Workflow notes, messages and reviews with no decision behind them are not in a digest; they stay where they are.
/// </summary>
public static class DigestOpens
{
    /// <summary>The route of a Home row with no page of its own: Home, with its Needs you panel open.</summary>
    public const string HomeRoute = "home/needs-you";

    /// <summary>The decisions and failures of both lists.</summary>
    /// <param name="home">The open and snoozed Home rows.</param>
    /// <param name="needsYou">The needs-you rows.</param>
    /// <returns>Each one once.</returns>
    public static IReadOnlyList<DigestOpen> Of(IReadOnlyList<HomeRow> home, IReadOnlyList<NeedsYouRow> needsYou) => throw new NotSupportedException();
}
