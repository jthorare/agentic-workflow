namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Classifies repositories into Workshop surface archetypes and reports explicit capability gaps.</summary>
public static class SurfaceArchetypes
{
    /// <summary>Evaluates supported capabilities and explicit missing-surface gaps for an archetype.</summary>
    /// <param name="input">Surface capability inputs.</param>
    /// <returns>The capability report.</returns>
    public static CapabilityReport Evaluate(CapabilityInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.Kind switch
        {
            HttpSurfaceKind.Web => EvaluateWeb(input),
            HttpSurfaceKind.Http => EvaluateHttp(input),
            HttpSurfaceKind.WorkerNone => EvaluateWorker(),
            _ => EvaluateWorker(),
        };
    }

    /// <summary>Classifies a repository into one of the four gauntlet archetypes from Pass-1 static signals.</summary>
    /// <param name="signals">Static discovery signals.</param>
    /// <returns>A human-readable archetype label and its surface kind.</returns>
    public static (string Label, HttpSurfaceKind Kind) Classify(ArchetypeSignals signals)
    {
        ArgumentNullException.ThrowIfNull(signals);
        if (signals.RouteCount <= 0)
        {
            return ("Background Worker", HttpSurfaceKind.WorkerNone);
        }

        if (!signals.HasHtmlRoot)
        {
            return ("Headless HTTP/Webhook API", HttpSurfaceKind.Http);
        }

        var hasMakefile = signals.Manifests.Any(static m => m.Contains("Makefile", StringComparison.OrdinalIgnoreCase));
        var hasPackageJson = signals.Manifests.Any(static m => m.Contains("package.json", StringComparison.OrdinalIgnoreCase));
        if (hasMakefile || (signals.HasCookieSession && !hasPackageJson))
        {
            return ("Server-Rendered Cookie App", HttpSurfaceKind.Web);
        }

        return ("SPA Web App", HttpSurfaceKind.Web);
    }

    private static CapabilityReport EvaluateWeb(CapabilityInput input)
    {
        List<string> supported = ["surface.web", "dom.xray", "browser.chaos", "split.personas", "time_strip", "capsule.web"];
        List<CapabilityGap> gaps = [];
        if (input.HasOtel)
        {
            supported.Add("otel.xray");
        }
        else
        {
            gaps.Add(new CapabilityGap("otel.xray", "No local OTel exporter configured; X-Ray stops cleanly at HTTP request."));
        }

        return new CapabilityReport(HttpSurfaceKind.Web, supported, gaps, input.HasBrowserUi, input.HasHttpRoutes, WebViewsRequired: true);
    }

    private static CapabilityReport EvaluateHttp(CapabilityInput input)
    {
        List<string> supported = ["surface.http", "http.replay", "webhook.duplicate_owned", "json.xray", "time_strip", "capsule.http"];
        if (input.HasOtel)
        {
            supported.Add("otel.xray");
        }

        CapabilityGap[] gaps =
        [
            new("dom.xray", "Headless Http surface (0 WebViews): no browser DOM; use JSON-path X-Ray."),
            new("browser.chaos", "Headless Http surface (0 WebViews): browser-only Clock/TZ/Network chaos handles are absent."),
            new("split.personas", "Headless Http surface (0 WebViews): browser split-session panes are absent."),
        ];
        return new CapabilityReport(HttpSurfaceKind.Http, supported, gaps, BrowserChaosSupported: false, input.HasHttpRoutes, WebViewsRequired: false);
    }

    private static CapabilityReport EvaluateWorker()
    {
        CapabilityGap[] gaps =
        [
            new("surface.web", "No browser UI or HTML routes detected in background worker."),
            new("surface.http", "No HTTP routes or listen port detected in background worker."),
            new("browser.chaos", "No Web surface: browser-only chaos handles are absent."),
            new("capsule.http", "No HTTP or DOM surface in this worker archetype."),
        ];
        return new CapabilityReport(HttpSurfaceKind.WorkerNone, ["learn.static_pass1"], gaps, BrowserChaosSupported: false, HttpWebhookSupported: false, WebViewsRequired: false);
    }
}
