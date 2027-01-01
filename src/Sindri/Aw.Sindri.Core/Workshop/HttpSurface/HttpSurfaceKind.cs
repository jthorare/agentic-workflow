namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Surface archetype classification for a repository under Workshop.</summary>
public enum HttpSurfaceKind
{
    /// <summary>Browser UI application serving HTML.</summary>
    Web = 0,

    /// <summary>Headless HTTP or webhook API with zero WebViews.</summary>
    Http = 1,

    /// <summary>Background worker with no HTTP or browser surface.</summary>
    WorkerNone = 2,
}
