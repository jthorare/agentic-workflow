namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>One step of the file.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">"command" or "server".</param>
/// <param name="Run">The program and its arguments.</param>
/// <param name="Dir">The folder it runs in, or null.</param>
/// <param name="Ready">The path that answers when a server is ready, or null.</param>
/// <param name="Settings">Its settings file, or null.</param>
/// <param name="Open">Whether this server's page opens.</param>
internal sealed record WorkshopStepView(string Name, string Kind, IReadOnlyList<string> Run, string? Dir, string? Ready, string? Settings, bool Open);
