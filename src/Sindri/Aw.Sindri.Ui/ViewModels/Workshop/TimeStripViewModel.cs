using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// View model for the Workshop Time Strip &amp; Chaos bar: manages collapsed/expanded state, active chaos rules,
/// D5 trust refusal banner, barrier release counts, proportional duration bars, and Uncovered resource tagging.
/// </summary>
#pragma warning disable MA0182 // why: standalone Workshop ViewModel wired by the stage shell PR to avoid merge conflicts
internal sealed class TimeStripViewModel(Func<string, int>? onReleaseBarrier = null) : ObservableObject
{
    private static readonly string[] _safeReadOnlyMethods = ["GET", "HEAD", "OPTIONS"];
    private readonly Func<string, int>? _onReleaseBarrier = onReleaseBarrier;
    private bool _userExpanded;

    /// <summary>Active chaos rules shown in the strip.</summary>
    public ObservableCollection<TimeStripRuleRow> Rules { get; } = [];

    /// <summary>Observed request flows shown as proportional bars.</summary>
    public ObservableCollection<TimeStripFlowRow> Flows { get; } = [];

    /// <summary>True when the Time Machine is expanded (manually or automatically due to a trust refusal).</summary>
    public bool IsExpanded => _userExpanded || HasRefusal;

    /// <summary>Current origin trust tier.</summary>
    public TimeStripTrustLevel TrustLevel
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(TrustBadge));
        }
    } = TimeStripTrustLevel.Foreign;

    /// <summary>Plain-language badge for the active trust tier.</summary>
    public string TrustBadge => TrustLevel switch
    {
        TimeStripTrustLevel.Owned => "Owned",
        TimeStripTrustLevel.Preview => "Preview",
        TimeStripTrustLevel.Foreign => "Foreign",
        _ => "Foreign",
    };

    /// <summary>Active D5 trust refusal message, or empty when clear.</summary>
    public string RefusalMessage
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasRefusal));
            OnChanged(nameof(IsExpanded));
        }
    } = string.Empty;

    /// <summary>True when a D5 trust refusal banner is visible.</summary>
    public bool HasRefusal => RefusalMessage.Length > 0;

    /// <summary>Number of requests currently held on chaos barriers.</summary>
    public int HeldCount { get; private set => Set(ref field, value); }

    /// <summary>Number of observed flows tagged as Uncovered.</summary>
    public int UncoveredCount => Flows.Count(static f => f.IsUncovered);

    /// <summary>True when one or more flows bypassed proxy coverage.</summary>
    public bool HasUncovered => UncoveredCount > 0;

    /// <summary>Toggles expanded/collapsed Time Strip visibility.</summary>
    internal void ToggleExpanded()
    {
        _userExpanded = !_userExpanded;
        OnChanged(nameof(IsExpanded));
    }

    /// <summary>Updates the active origin trust tier and clears stale refusal messages.</summary>
    /// <param name="level">New trust level.</param>
    internal void SetTrustLevel(TimeStripTrustLevel level)
    {
        TrustLevel = level;
        RefusalMessage = string.Empty;
    }

    /// <summary>Adds a chaos rule after enforcing the D5 trust guard against the current trust tier.</summary>
    /// <param name="rule">Rule to add.</param>
    /// <returns>True when accepted; false when refused by D5 or invalid.</returns>
    internal bool AddRule(TimeStripRuleRow rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (string.IsNullOrWhiteSpace(rule.Id) || Rules.Any(r => string.Equals(r.Id, rule.Id, StringComparison.Ordinal)))
        {
            RefusalMessage = "Rule id must be non-empty and unique.";
            return false;
        }

        if (rule.Action == TimeStripActionKind.HoldUntil && string.IsNullOrWhiteSpace(rule.BarrierId))
        {
            RefusalMessage = "HoldUntil rules require a barrier id.";
            return false;
        }

        if (TrustLevel != TimeStripTrustLevel.Owned && IsWriteOrMutationRule(rule))
        {
            RefusalMessage = $"Refused {rule.Action} rule on {TrustBadge} origin for method '{FormatMethod(rule.Method)}'.";
            return false;
        }

        RefusalMessage = string.Empty;
        Rules.Add(rule);
        return true;
    }

    /// <summary>Removes an active rule by id.</summary>
    /// <param name="ruleId">Rule identifier.</param>
    /// <returns>True when removed.</returns>
    internal bool RemoveRule(string ruleId)
    {
        var existing = Rules.FirstOrDefault(r => string.Equals(r.Id, ruleId, StringComparison.Ordinal));
        return existing is not null && Rules.Remove(existing);
    }

    /// <summary>Clears all active rules and any refusal banner.</summary>
    internal void ClearRules()
    {
        Rules.Clear();
        RefusalMessage = string.Empty;
    }

    /// <summary>Records an observed flow row and refreshes Uncovered badge counts.</summary>
    /// <param name="flow">Observed flow row.</param>
    internal void RecordFlow(TimeStripFlowRow flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        Flows.Add(flow);
        OnChanged(nameof(UncoveredCount));
        OnChanged(nameof(HasUncovered));
    }

    /// <summary>Updates the currently held barrier count.</summary>
    /// <param name="heldCount">New held count.</param>
    internal void SetHeldCount(int heldCount) => HeldCount = Math.Max(0, heldCount);

    /// <summary>Releases a named barrier and subtracts the exact released count from <see cref="HeldCount"/>.</summary>
    /// <param name="barrierId">Barrier identifier.</param>
    /// <returns>Number of held requests released by the backing engine.</returns>
    internal int ReleaseBarrier(string barrierId)
    {
        if (string.IsNullOrWhiteSpace(barrierId))
        {
            return 0;
        }

        var released = Math.Max(0, _onReleaseBarrier?.Invoke(barrierId.Trim()) ?? 0);
        HeldCount = Math.Max(0, HeldCount - released);
        return released;
    }

    /// <summary>Computes a proportional bar width in [88, 220] points from measured duration.</summary>
    /// <param name="durationMs">Flow duration in milliseconds.</param>
    /// <param name="maxDurationMs">Maximum duration across visible flows.</param>
    /// <returns>Proportional width in points.</returns>
    internal static double ProportionalBarWidth(double durationMs, double maxDurationMs)
    {
        if (maxDurationMs <= 0.0 || durationMs <= 0.0)
        {
            return 112.0;
        }

        var ratio = Math.Clamp(durationMs / maxDurationMs, 0.0, 1.0);
        return Math.Round(88.0 + (ratio * 132.0), MidpointRounding.AwayFromZero);
    }

    private static bool IsWriteOrMutationRule(TimeStripRuleRow rule)
    {
        if (rule.Action == TimeStripActionKind.Duplicate)
        {
            return true;
        }

        var method = (rule.Method ?? string.Empty).Trim();
        return method.Length == 0
            || !_safeReadOnlyMethods.Contains(method, StringComparer.OrdinalIgnoreCase);
    }

    private static string FormatMethod(string method) =>
        string.IsNullOrWhiteSpace(method) ? "*" : method.Trim();
}
#pragma warning restore MA0182
