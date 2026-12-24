namespace Aw.Sindri.Core.Profile;

/// <summary>The globs of a profile's living docs (<c xml:lang="en">workflow.docs.livingDocs</c>): the context engine reads them as <c xml:lang="en">ContextRepo.LivingDocs</c> and indexes the git-tracked files they match beside the doc globs.</summary>
public static class RepoLivingDocs
{
    /// <summary>The living-doc globs every repo of <paramref name="profile"/> takes.</summary>
    /// <param name="profile">The approved profile.</param>
    /// <returns>The globs, or null when the profile names none.</returns>
    public static IReadOnlyList<string>? For(SindriProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.Workflow?.Docs?.LivingDocs is { Count: > 0 } globs ? globs : null;
    }
}
