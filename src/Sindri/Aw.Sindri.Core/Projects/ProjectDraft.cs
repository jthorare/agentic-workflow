using Aw.Sindri.Core.Projects.Vocabulary;

namespace Aw.Sindri.Core.Projects;

/// <summary>What the owner typed to attach a Linear project or add one by hand (projects page spec §5.3).</summary>
/// <param name="Linear">The Linear project ('linear:project/&lt;id&gt;'), or null for a hand-made project.</param>
/// <param name="Name">The name; required when <paramref name="Linear"/> is null.</param>
/// <param name="State">The owner's state, or null.</param>
/// <param name="Links">The links, or null for none.</param>
/// <param name="Notes">The free-form notes (at most 16,384 characters, line breaks allowed), or null.</param>
/// <param name="Target">The target date, or null.</param>
/// <param name="Branches">The typed branch and branch-prefix sources (#4499), or null.</param>
/// <param name="Items">The typed work-item id sources (#4499), or null.</param>
public sealed record ProjectDraft(string? Linear = null, string? Name = null, ProjectState? State = null, IReadOnlyList<string>? Links = null, string? Notes = null, DateOnly? Target = null,
    IReadOnlyList<Sources.BranchSource>? Branches = null,
    IReadOnlyList<string>? Items = null)
{
    /// <summary>How many of <see cref="Branches"/> came from the project the owner led before (#4702), so a refusal over the cap can say so; 0 when the owner typed them.</summary>
    public int CarriedBranches { get; init; }
}
