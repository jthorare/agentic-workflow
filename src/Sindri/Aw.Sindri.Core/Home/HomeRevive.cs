namespace Aw.Sindri.Core.Home;

/// <summary>
/// When a done row comes back (home spec §5.4): only on activity addressed to the owner and newer than the moment they marked it done.
/// Quiet sources, older activity and activity aimed at someone else never revive it.
/// </summary>
public static class HomeRevive
{
    private static readonly Dictionary<HomeKind, HomeActivityKind> _revivingKinds = new()
    {
        [HomeKind.AgentAsking] = HomeActivityKind.SessionAsking,
        [HomeKind.ReviewRequested] = HomeActivityKind.ReviewRequested,
        [HomeKind.ReviewNewCommits] = HomeActivityKind.NewHead,
    };

    /// <summary>Decides whether a done row returns.</summary>
    /// <param name="doneAt">When the owner marked the row done.</param>
    /// <param name="doneHeadSha">The PR head commit the row held when it was marked done, or null.</param>
    /// <param name="activity">What the collector sees now.</param>
    /// <returns>The decision.</returns>
    public static HomeReviveDecision Decide(DateTimeOffset doneAt, string? doneHeadSha, HomeActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        if (activity.Kind == HomeActivityKind.None)
        {
            return new HomeReviveDecision(Revive: false, "no activity");
        }

        if (!activity.AddressedToOwner)
        {
            return new HomeReviveDecision(Revive: false, "not addressed to the owner");
        }

        if (activity.At <= doneAt)
        {
            return new HomeReviveDecision(Revive: false, "not newer than done");
        }

        if (activity.Kind == HomeActivityKind.NewHead && activity.HeadSha is not null && string.Equals(activity.HeadSha, doneHeadSha, StringComparison.Ordinal))
        {
            return new HomeReviveDecision(Revive: false, "same head commit");
        }

        return new HomeReviveDecision(Revive: true, activity.Kind switch
        {
            HomeActivityKind.SessionAsking => "session asked again",
            HomeActivityKind.CiRed => "CI red on your PR",
            HomeActivityKind.NewHead => "new commits on the PR",
            HomeActivityKind.ReviewRequested or HomeActivityKind.None => "review requested",
            _ => throw new ArgumentOutOfRangeException(nameof(activity), activity.Kind, message: null),
        });
    }

    /// <summary>Reads what a freshly collected row says about its source, for a row that was marked done.</summary>
    /// <param name="fresh">The row the collector wants now.</param>
    /// <returns>The observation; <see cref="HomeActivityKind.None"/> for a kind that cannot revive a done row yet.</returns>
    public static HomeActivity ActivityOf(HomeRow fresh)
    {
        ArgumentNullException.ThrowIfNull(fresh);
        // why: the collectors carry no mentions or own-thread replies yet (#3276), and no CI-red or head-sha field, so a row's start time stands for "newer"
        var kind = _revivingKinds.TryGetValue(fresh.Kind, out var found) ? found : HomeActivityKind.None;
        return new HomeActivity(kind, fresh.Since, string.Equals(fresh.WaitsOn, "you", StringComparison.Ordinal), HeadSha: null);
    }
}
