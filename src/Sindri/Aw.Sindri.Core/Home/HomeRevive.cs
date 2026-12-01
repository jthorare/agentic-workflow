namespace Aw.Sindri.Core.Home;

/// <summary>
/// When a done row comes back (home spec §5.4): only on activity addressed to the owner and newer than the moment they marked it done.
/// Quiet sources, older activity and activity aimed at someone else never revive it.
/// </summary>
public static class HomeRevive
{
    /// <summary>Decides whether a done row returns.</summary>
    /// <param name="doneAt">When the owner marked the row done.</param>
    /// <param name="doneHeadSha">The PR head commit the row held when it was marked done, or null.</param>
    /// <param name="activity">What the collector sees now.</param>
    /// <returns>The decision.</returns>
    public static HomeReviveDecision Decide(DateTimeOffset doneAt, string? doneHeadSha, HomeActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        return new HomeReviveDecision(Revive: false, "stub");
    }

    /// <summary>Reads what a freshly collected row says about its source, for a row that was marked done.</summary>
    /// <param name="fresh">The row the collector wants now.</param>
    /// <returns>The observation; <see cref="HomeActivityKind.None"/> for a kind that cannot revive a done row yet.</returns>
    public static HomeActivity ActivityOf(HomeRow fresh)
    {
        ArgumentNullException.ThrowIfNull(fresh);
        return new HomeActivity(HomeActivityKind.None, fresh.Since, AddressedToOwner: false, HeadSha: null);
    }
}
