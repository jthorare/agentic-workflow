using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>Checks the profile's 'boards:' block.</summary>
internal static class BoardRules
{
    internal static Error? Check(BoardSettings? boards) =>
        boards?.MaxConcurrentAgents is < 0
            ? SindriErrors.ProfileInvalid.With("boards.maxConcurrentAgents: must be 0 (no limit) or a whole number above 0")
            : null;
}
