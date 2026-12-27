namespace Aw.Sindri.Ui.Terminal;

/// <summary>What became of one file sent to Sindri.</summary>
/// <param name="Path">The stored path, or null when it was not kept.</param>
/// <param name="Held">True when the agent is asking something, so the path is not typed.</param>
/// <param name="Refusal">Why it was not kept, or null.</param>
internal sealed record TerminalAttached(string? Path, string? Refusal, bool Held = false);
