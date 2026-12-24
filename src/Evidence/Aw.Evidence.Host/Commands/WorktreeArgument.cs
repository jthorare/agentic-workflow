using Aw.Evidence.Core.Settings;

namespace Aw.Evidence.Host.Commands;

/// <summary>
/// The worktree whose stack slot doctor and provenance target: UI_EVIDENCE_WORKTREE names one outright (refused without a slot there).
/// Otherwise the current checkout's slot is used when it has a slot file, and the main stack when it has none (or no slots are configured).
/// </summary>
internal static class WorktreeArgument
{
    internal const string Variable = "UI_EVIDENCE_WORKTREE";

    internal static string? Resolve(IEvidenceSettings settings)
    {
        // A Sindri bugfix run names its checkout whether or not the repo has slots; without them that means the main stack.
        if (settings.Slots is null && BugfixPreflight.Applies)
        {
            return null;
        }

        if (Environment.GetEnvironmentVariable(Variable) is { } named && !string.IsNullOrWhiteSpace(named))
        {
            return named;
        }

        if (settings.Slots is not { } slots)
        {
            return null;
        }

        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            if (IsCheckoutRoot(directory.FullName))
            {
                return File.Exists(Path.Combine(directory.FullName, slots.FileName)) ? directory.FullName : null;
            }
        }

        return null;
    }

    /// <summary>Whether the directory holds a .git (a repository, or the file that marks a linked worktree).</summary>
    internal static bool IsCheckoutRoot(string directory) => Path.Exists(Path.Combine(directory, ".git"));
}
