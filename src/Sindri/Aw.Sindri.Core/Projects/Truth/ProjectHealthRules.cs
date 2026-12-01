namespace Aw.Sindri.Core.Projects.Truth;

/// <summary>The fixed rules behind the derived health, the one place their words and thresholds live (issue 3168). Stub: the fix fills it.</summary>
public static class ProjectHealthRules
{
    /// <summary>The rules, the definition of a blocked PR first, then the levels worst to best.</summary>
    public static IReadOnlyList<ProjectHealthRule> All { get; } = [];
}
