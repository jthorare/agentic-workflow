using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Launching;

/// <summary>The launcher's clock and limits (UI spec E-1): how many starts are set up at once, how long a request may wait for its place, and how long a start may take from then on.</summary>
/// <param name="Clock">The clock every limit is measured on.</param>
/// <param name="Deadline">A request handed out longer ago than this is never launched; the sweep fails it with SND-LAUNCH-007.</param>
/// <param name="LaunchLimit">One 'ILauncher.Launch' that takes longer is SND-LAUNCH-009, the time its worktree takes left out.</param>
/// <param name="ClaimReserve">A request is claimed only while at least this much of its deadline remains, so a launch never opens a window after the deadline.</param>
/// <param name="CheckoutLimit">A launch whose worktree takes longer is SND-LAUNCH-009 too.</param>
internal sealed record LaunchTimings(TimeProvider Clock, TimeSpan Deadline, TimeSpan LaunchLimit, TimeSpan ClaimReserve, TimeSpan CheckoutLimit)
{
    /// <summary>How many starts are set up at once. Each one checks out a whole repo, so more at a time make every one of them slower.</summary>
    public int AtOnce { get; init; } = 2;

    /// <summary>A request that waited longer than this for its place is failed with SND-LAUNCH-007.</summary>
    public TimeSpan QueueLimit { get; init; } = LaunchRules.QueueLimit;

    /// <summary>A 60 s deadline, a 30 s limit on one launch, a 30 s reserve and 120 s for the worktree, on <paramref name="clock"/>. A checkout of a large repo takes 10 to 25 s on a busy computer, and took over 30 s at times (2027-01-01).</summary>
    /// <param name="clock">The clock.</param>
    /// <returns>The limits.</returns>
    public static LaunchTimings For(TimeProvider clock) =>
        new(clock, LaunchRules.StartDeadline, LaunchRules.LaunchLimit, TimeSpan.FromSeconds(30), LaunchRules.CheckoutLimit);
}
