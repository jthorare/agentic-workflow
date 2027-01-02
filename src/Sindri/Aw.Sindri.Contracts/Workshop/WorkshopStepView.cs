namespace Aw.Sindri.Contracts.Workshop;

/// <summary>One step of the file.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">"command", "server" or "app".</param>
/// <param name="Run">The program and its arguments.</param>
/// <param name="Dir">The folder it runs in, or null.</param>
/// <param name="Ready">The path that answers when a server or probed app is ready, or null.</param>
/// <param name="Settings">Its settings file, or null.</param>
/// <param name="Open">Whether this server's page opens.</param>
/// <param name="Env">Explicit environment variables for this step, or null.</param>
/// <param name="DependsOn">Step names that must finish or become ready before this step starts, or null.</param>
/// <param name="ReadyTimeout">How long Sindri waits for this step's readiness probe, or null for default.</param>
public sealed record WorkshopStepView(
    string Name,
    string Kind,
    IReadOnlyList<string> Run,
    string? Dir,
    string? Ready,
    string? Settings,
    bool Open,
    IReadOnlyDictionary<string, string>? Env = null,
    IReadOnlyList<string>? DependsOn = null,
    TimeSpan? ReadyTimeout = null);
