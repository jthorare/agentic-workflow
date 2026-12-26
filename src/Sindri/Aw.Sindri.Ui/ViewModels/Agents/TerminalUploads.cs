using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>How the open socket's terminal takes a file: keep it at that session's Sindri, then paste its path into the pane.</summary>
/// <param name="Keep">Keeps the bytes under a name, for the session.</param>
/// <param name="Paste">Pastes text into the pane.</param>
internal sealed record TerminalUploads(
    Func<string, byte[], CancellationToken, Task<TerminalAttached>> Keep,
    Func<string, CancellationToken, Task<TerminalKeyFate>> Paste);
