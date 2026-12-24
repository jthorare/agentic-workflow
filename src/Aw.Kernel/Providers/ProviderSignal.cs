namespace Aw.Kernel.Providers;

/// <summary>What a provider's own session file says about the account's usage.</summary>
/// <param name="Windows">The usage windows.</param>
/// <param name="LimitReached">Whether the provider says a limit is reached now.</param>
public sealed record ProviderSignal(IReadOnlyList<ProviderWindow> Windows, bool LimitReached)
{
    /// <summary>When the provider reported it; null when the line carries no time.</summary>
    public DateTimeOffset? ObservedAt { get; init; }

    /// <summary>The share left in the fullest window; null with no window.</summary>
    public double? RemainingPct => Windows.Count == 0 ? null : 100 - Windows.Max(static w => w.UsedPct);
}
