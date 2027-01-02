using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): an agent at the daily budget (issue 5696).</summary>
internal static partial class Labels
{
    /// <summary>The sheet's heading.</summary>
    public const string ExtraUsageTitle = "Today's model budget is used up";

    /// <summary>The safe answer.</summary>
    public const string ExtraUsagePause = "Pause";

    /// <summary>The answer that gives the work to another agent.</summary>
    public const string ExtraUsageFallback = "Switch agent";

    /// <summary>The answer that spends money.</summary>
    public const string ExtraUsageApprove = "Allow one request";

    /// <summary>The caption of the amount.</summary>
    public const string ExtraUsageMax = "Most this one request may cost, in US dollars";

    /// <summary>What each answer does.</summary>
    public const string ExtraUsageEffects =
        "Pause sends nothing more of this agent today. Allow one request lets the next request pass the budget once, then Sindri asks again.";

    /// <summary>The amount is not a number.</summary>
    internal const string ExtraUsageBadAmount = "Type an amount in dollars, for example 0.50.";

    /// <summary>Sindri doesn't answer.</summary>
    internal const string ExtraUsageNotRunning = "Sindri isn't running, so the answer wasn't sent.";

    /// <summary>The launch is paused.</summary>
    internal const string ExtraUsagePausedLine = "Paused. It sends nothing more today unless you allow a request.";

    /// <summary>Nobody answered in time.</summary>
    internal const string ExtraUsageUnansweredLine = "Nobody answered, so it stays inside the budget. You can still answer.";

    /// <summary>One request is allowed.</summary>
    internal const string ExtraUsageApprovedLine = "You allowed one request.";

    /// <summary>Another agent takes over.</summary>
    internal const string ExtraUsageFallbackLine = "Another agent takes the work over when this turn ends.";

    /// <summary>The Wall chip while the owner is asked, and after an approval.</summary>
    internal const string QuotaChipExtra = "\u25B2 Extra-usage";

    /// <summary>The Wall chip of a paused pane.</summary>
    internal const string QuotaChipPaused = "\u2715 SND-QUOTA-001";

    /// <summary>The Wall chip while another agent takes over.</summary>
    internal const string QuotaChipFallback = "\u25B2 Switching agent";

    /// <summary>The chip's words while the owner is asked.</summary>
    /// <param name="microUsd">The most the request can cost.</param>
    /// <returns>The words.</returns>
    internal static string QuotaTipAsking(long microUsd) =>
        $"Today's model budget is used up. The next request can cost up to {Dollars(microUsd)}. Press to answer.";

    /// <summary>The chip's words of a paused pane.</summary>
    internal const string QuotaTipPaused = "You paused this agent until midnight UTC. Press to allow one request or to switch the agent.";

    /// <summary>The chip's words when nobody answered.</summary>
    internal const string QuotaTipUnanswered =
        "Today's model budget is used up and nobody answered. Requests that don't fit wait for midnight UTC. Press to answer.";

    /// <summary>What the agent needs.</summary>
    /// <param name="name">The agent's session.</param>
    /// <param name="microUsd">The most the request can cost.</param>
    /// <returns>The sentence.</returns>
    internal static string ExtraUsageNeeds(string name, long microUsd) =>
        $"{name} waits. Its next request can cost up to {Dollars(microUsd)}, and that doesn't fit.";

    /// <summary>What happens without an answer, and when.</summary>
    /// <param name="left">The time left.</param>
    /// <returns>"… Time left: 4:32".</returns>
    internal static string ExtraUsageCountdown(TimeSpan left) =>
        string.Create(CultureInfo.InvariantCulture, $"Without an answer it stays inside the budget. Time left: {(int)left.TotalMinutes}:{left.Seconds:00}");

    /// <summary>How many more agents wait.</summary>
    /// <param name="more">The others.</param>
    /// <returns>"2 more agents wait"; empty for none.</returns>
    internal static string ExtraUsageMore(int more) => more switch
    {
        <= 0 => string.Empty,
        1 => "1 more agent waits",
        _ => string.Create(CultureInfo.InvariantCulture, $"{more} more agents wait"),
    };

    /// <summary>An amount to type over.</summary>
    /// <param name="microUsd">Millionths of a dollar.</param>
    /// <returns>"0.42".</returns>
    internal static string Amount(long microUsd) => (microUsd / 1_000_000m).ToString("0.00####", CultureInfo.InvariantCulture);

    private static string Dollars(long microUsd) => "$" + Amount(microUsd);
}
