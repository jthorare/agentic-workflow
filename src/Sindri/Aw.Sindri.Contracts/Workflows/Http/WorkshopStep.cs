using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One step of a workshop file: what a person approves and Sindri starts.</summary>
/// <param name="Name">Its name, unique in the file.</param>
/// <param name="Kind">A command, a server, or a native app.</param>
/// <param name="Run">The program and its arguments; no shell reads them. An argument may hold '{port}' (the server's own port) or '{port:name}' (an earlier server's).</param>
/// <param name="Dir">The folder it runs in, relative to the worktree; null for the worktree itself.</param>
/// <param name="Ready">The path that answers when a server (or probed app) is ready; null for a command or unprobed app.</param>
/// <param name="Settings">A file with settings, relative to the worktree, that become environment variables; its values are never shown.</param>
/// <param name="Open">Whether this server's page is the one that opens.</param>
/// <param name="Env">Explicit environment variables for this step; overrides settings files while PORT and STEP_*_PORT still win.</param>
/// <param name="DependsOn">Names of steps that must finish or become ready before this step starts.</param>
/// <param name="ReadyTimeout">How long Sindri waits for this step's readiness probe before failing; null uses the runner's default.</param>
public sealed record WorkshopStep(
    string Name,
    WorkshopStepKind Kind,
    IReadOnlyList<string> Run,
    string? Dir = null,
    string? Ready = null,
    string? Settings = null,
    bool Open = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? Env = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? DependsOn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TimeSpan? ReadyTimeout = null);
