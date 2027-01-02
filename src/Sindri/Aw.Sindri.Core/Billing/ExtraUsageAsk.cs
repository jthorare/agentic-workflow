using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Billing;

/// <summary>One launch whose request did not fit the daily cap, and what the owner said about it. It lasts for its UTC day: the cap is whole again after it.</summary>
/// <param name="Launch">The launch.</param>
/// <param name="NeededMicroUsd">The most the refused request can cost.</param>
/// <param name="AskedAt">When the owner was asked.</param>
/// <param name="ExpiresAt">When an unanswered ask counts as paused.</param>
/// <param name="State">Where it stands.</param>
/// <param name="MaxMicroUsd">What the owner approved for one request, or null.</param>
public sealed record ExtraUsageAsk(
    LaunchId Launch, long NeededMicroUsd, DateTimeOffset AskedAt, DateTimeOffset ExpiresAt, ExtraUsageState State, long? MaxMicroUsd = null)
{
    /// <summary>How long the owner has to answer.</summary>
    public static TimeSpan AnswerTime { get; } = TimeSpan.FromMinutes(5);

    /// <summary>A new ask.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="neededMicroUsd">The most the refused request can cost.</param>
    /// <param name="now">The time of the refusal.</param>
    /// <returns>The ask.</returns>
    public static ExtraUsageAsk New(LaunchId launch, long neededMicroUsd, DateTimeOffset now) =>
        new(launch, neededMicroUsd, now, now + AnswerTime, ExtraUsageState.Asking);

    /// <summary>The ask after one more refused request. An approval covers one request, so the next refusal asks again; a pause or a fallback stands.</summary>
    /// <param name="neededMicroUsd">The most the refused request can cost.</param>
    /// <param name="now">The time of the refusal.</param>
    /// <returns>The ask.</returns>
    public ExtraUsageAsk Refused(long neededMicroUsd, DateTimeOffset now) =>
        !IsOf(now) || State == ExtraUsageState.Approved ? New(Launch, neededMicroUsd, now) : this with { NeededMicroUsd = neededMicroUsd };

    /// <summary>The ask as it stands now: unanswered past its time is paused.</summary>
    /// <param name="now">The time.</param>
    /// <returns>The ask.</returns>
    public ExtraUsageAsk At(DateTimeOffset now) =>
        State == ExtraUsageState.Asking && ExpiresAt <= now ? this with { State = ExtraUsageState.Paused } : this;

    /// <summary>Whether it belongs to the UTC day of <paramref name="now"/>.</summary>
    /// <param name="now">The time.</param>
    /// <returns>True on the same day.</returns>
    public bool IsOf(DateTimeOffset now) => AskedAt.UtcDateTime.Date == now.UtcDateTime.Date;

    /// <summary>The ask after the owner's answer.</summary>
    /// <param name="decision">The answer.</param>
    /// <returns>The ask, or SND-CLI-003 for an approval below what the request needs.</returns>
    public Result<ExtraUsageAsk> Decide(ExtraUsageDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (decision.Action != ExtraUsageAction.Approve)
        {
            return this with { State = decision.Action == ExtraUsageAction.Fallback ? ExtraUsageState.Fallback : ExtraUsageState.Paused, MaxMicroUsd = null };
        }

        var max = decision.MaxMicroUsd ?? NeededMicroUsd;
        return max < NeededMicroUsd
            ? SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture,
                $"The request can cost up to {NeededMicroUsd / 1_000_000m:0.00####} USD, so maxMicroUsd is at least {NeededMicroUsd}"))
            : this with { State = ExtraUsageState.Approved, MaxMicroUsd = max };
    }
}
