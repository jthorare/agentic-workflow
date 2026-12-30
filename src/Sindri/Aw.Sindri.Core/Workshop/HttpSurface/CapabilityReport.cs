namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Explicit supported capabilities and missing-surface gaps for one repository archetype.</summary>
/// <param name="Kind">Surface kind.</param>
/// <param name="Supported">Capabilities available on this surface.</param>
/// <param name="Gaps">Capabilities explicitly unavailable on this surface.</param>
/// <param name="BrowserChaosSupported">True when browser-only chaos handles are supported.</param>
/// <param name="HttpWebhookSupported">True when HTTP request and webhook replay are supported.</param>
/// <param name="WebViewsRequired">True when a WebView is required (false for Http and WorkerNone).</param>
public sealed record CapabilityReport(
    HttpSurfaceKind Kind,
    IReadOnlyList<string> Supported,
    IReadOnlyList<CapabilityGap> Gaps,
    bool BrowserChaosSupported,
    bool HttpWebhookSupported,
    bool WebViewsRequired);
