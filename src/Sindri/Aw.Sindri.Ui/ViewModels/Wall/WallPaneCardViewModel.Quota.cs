using Aw.Sindri.Contracts.Quota;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>The daily budget's chip in a pane's header (<see cref="WallPaneCardViewModel"/>, continued; issue 5696).</summary>
internal sealed partial class WallPaneCardViewModel
{
    /// <summary>Non-collapsible quota alert text (e.g. "▲ Extra-usage" or "✕ SND-QUOTA-001"), or empty.</summary>
    public string QuotaAlertText
    {
        get;
        internal set
        {
            var cleaned = WallSanitizer.Clean(value);
            if (string.Equals(field, cleaned, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, cleaned);
            Changed(nameof(HasQuotaAlert), nameof(IsQuotaError));
        }
    } = string.Empty;

    /// <summary>True when a non-collapsible quota alert pill must be shown at 340 px @ 1.3x.</summary>
    public bool HasQuotaAlert => QuotaAlertText.Length > 0;

    /// <summary>True when the quota alert is an error (e.g. SND-QUOTA-001).</summary>
    public bool IsQuotaError => QuotaAlertText.Contains("SND-QUOTA", StringComparison.OrdinalIgnoreCase) || QuotaAlertText.StartsWith('✕');

    /// <summary>What the quota alert means, in words: its tooltip and its accessible name.</summary>
    public string QuotaAlertTip { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The Sindri launch of the pane's session, or null.</summary>
    public string? LaunchId { get; private set; }

    private static (string Text, string Tip) QuotaAlert(SessionQuotaView? quota) => quota?.State switch
    {
        ExtraUsageView.Asking => (Labels.QuotaChipExtra, Labels.QuotaTipAsking(quota.NeededMicroUsd)),
        ExtraUsageView.Paused => (Labels.QuotaChipPaused, Labels.QuotaTipPaused),
        ExtraUsageView.Unanswered => (Labels.QuotaChipPaused, Labels.QuotaTipUnanswered),
        ExtraUsageView.Approved => (Labels.QuotaChipExtra, Labels.ExtraUsageApprovedLine),
        ExtraUsageView.Fallback => (Labels.QuotaChipFallback, Labels.ExtraUsageFallbackLine),
        _ => (string.Empty, string.Empty),
    };
}
