using Aw.Sindri.Core.Workshop.HttpSurface;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Read-only Pass-1 inspector that classifies a gauntlet fixture directory into a Workshop surface archetype with zero subprocesses.</summary>
internal static class GauntletFixtureInspector
{
    private static readonly string[] _manifestCandidates = ["package.json", "Makefile", "pyproject.toml", "go.mod", "Cargo.toml"];
    private static readonly string[] _sourceExtensions = [".mjs", ".js", ".ts", ".py", ".go", ".cs"];

    /// <summary>Reads manifest and source text in <paramref name="directory"/> (0 subprocesses) and returns its archetype classification and capability report.</summary>
    /// <param name="directory">Repository or fixture folder.</param>
    /// <returns>The label, surface kind, and explicit capability report.</returns>
    internal static (string Label, HttpSurfaceKind Kind, CapabilityReport Report) Inspect(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var manifests = _manifestCandidates.Where(m => File.Exists(Path.Combine(directory, m))).ToList();
        var (routes, hasHtml, hasCookie, hasOtel) = ScanSources(directory);
        var signals = new ArchetypeSignals(manifests, routes, hasHtml, hasCookie);
        var (label, kind) = SurfaceArchetypes.Classify(signals);
        var report = SurfaceArchetypes.Evaluate(new CapabilityInput(kind, HasHttpRoutes: routes > 0, HasBrowserUi: kind == HttpSurfaceKind.Web, HasOtel: hasOtel));
        return (label, kind, report);
    }

    private static (int Routes, bool HasHtml, bool HasCookie, bool HasOtel) ScanSources(string directory)
    {
        var routes = 0;
        var hasHtml = false;
        var hasCookie = false;
        var hasOtel = false;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
        {
            var ext = Path.GetExtension(file);
            if (!_sourceExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            if (text.Contains("/health", StringComparison.Ordinal) || text.Contains("/api/", StringComparison.Ordinal) || text.Contains("/webhooks/", StringComparison.Ordinal))
            {
                routes++;
            }

            if (text.Contains("text/html", StringComparison.OrdinalIgnoreCase) || text.Contains("<!doctype html", StringComparison.OrdinalIgnoreCase))
            {
                hasHtml = true;
            }

            if (text.Contains("Set-Cookie", StringComparison.OrdinalIgnoreCase))
            {
                hasCookie = true;
            }

            if (text.Contains("traceparent", StringComparison.OrdinalIgnoreCase))
            {
                hasOtel = true;
            }
        }

        return (routes, hasHtml, hasCookie, hasOtel);
    }
}
