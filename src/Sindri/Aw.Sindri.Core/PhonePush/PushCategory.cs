namespace Aw.Sindri.Core.PhonePush;

/// <summary>The phone uses the alert category to choose its authenticated actions.</summary>
public enum PushCategory
{
    /// <summary>A question the host classified as low risk.</summary>
    NeedsYou,

    /// <summary>A risky or unclassified wait. Open the app to act.</summary>
    NeedsYouHighRisk,

    /// <summary>A pull request awaits review.</summary>
    PrReady,

    /// <summary>A card asked the Mate a question.</summary>
    MateUpdate,

    /// <summary>Reload counts in the background.</summary>
    WidgetRefresh,
}
