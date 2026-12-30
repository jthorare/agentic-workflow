using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop;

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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TimeSpan? ReadyTimeout = null)
{
    /// <summary>The environment variable name that carries a server step's allocated port.</summary>
    /// <param name="stepName">The step's name (for example, 'api-server').</param>
    /// <returns>The upper-snake variable name (for example, 'STEP_API_SERVER_PORT').</returns>
    public static string PortVariable(string stepName)
    {
        ArgumentNullException.ThrowIfNull(stepName);
        return WorkshopPorts.StepPortVariable(stepName);
    }

    /// <summary>The program and its arguments with the ports filled in.</summary>
    /// <param name="ports">The port of each server started so far, this step's own too, by name.</param>
    /// <returns>The words.</returns>
    public IReadOnlyList<string> Words(IReadOnlyDictionary<string, int> ports)
    {
        ArgumentNullException.ThrowIfNull(ports);
        return [.. Run.Select(word => WorkshopPorts.Fill(word, server => ports[server.Length == 0 ? Name : server]))];
    }
}
