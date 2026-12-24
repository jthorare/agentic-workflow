using Aw.Sindri.Core.Challenges;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ContextCalls;

/// <summary>
/// Import a map file as the current map (context spec §8.7), a protected command (engine spec §4.2, README X30). Without a
/// hash it checks the file and shows its content hash. With one it imports the file when the hash still matches. No typed
/// challenge (owner q93); the engine refuses an agent session's import (SND-CONTEXT-020).
/// </summary>
/// <param name="Path">The map file's absolute path, outside every git worktree.</param>
/// <param name="Hash">The content hash to import, or null to see it.</param>
/// <param name="Answer">Not read: there is no typed challenge.</param>
public sealed record ImportContextMapRequest(string Path, string? Hash = null, ChallengeAnswer? Answer = null) : ICommand<ImportContextMapResponse>;
