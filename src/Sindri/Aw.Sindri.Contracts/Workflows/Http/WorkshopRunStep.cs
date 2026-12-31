using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One step of a run.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">A command or a server.</param>
/// <param name="State">Where it is.</param>
/// <param name="Port">The server's port; null for a command.</param>
/// <param name="ExitCode">What it ended with, when it ended by itself.</param>
/// <param name="Lines">The last lines it printed, with settings and secrets taken out.</param>
public sealed record WorkshopRunStep(string Name, WorkshopStepKind Kind, WorkshopStepState State, int? Port, int? ExitCode, IReadOnlyList<string> Lines);
