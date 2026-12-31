namespace Aw.Sindri.Contracts.Workshop;

/// <summary>One step of a run.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">"command" or "server".</param>
/// <param name="State">"waiting", "running", "ready", "done", "stopped" or "failed".</param>
/// <param name="Port">The server's port, or null.</param>
/// <param name="ExitCode">What it ended with, when it ended by itself.</param>
/// <param name="Lines">Its last lines, with settings and secrets taken out.</param>
public sealed record WorkshopRunStepView(string Name, string Kind, string State, int? Port, int? ExitCode, IReadOnlyList<string> Lines);
