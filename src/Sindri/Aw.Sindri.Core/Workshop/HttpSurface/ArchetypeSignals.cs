namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Read-only Pass-1 discovery signals used to classify a repository's Workshop surface archetype without spawning subprocesses.</summary>
/// <param name="Manifests">Discovered manifest filenames (for example package.json, Makefile, pyproject.toml).</param>
/// <param name="RouteCount">Number of HTTP routes discovered statically.</param>
/// <param name="HasHtmlRoot">Whether the root route returns HTML.</param>
/// <param name="HasCookieSession">Whether server-rendered cookie sessions were detected.</param>
public sealed record ArchetypeSignals(
    IReadOnlyList<string> Manifests,
    int RouteCount,
    bool HasHtmlRoot = false,
    bool HasCookieSession = false);
