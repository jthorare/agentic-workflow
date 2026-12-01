using Aw.Sindri.Core.Projects.Sources;

namespace Aw.Sindri.Core.Projects;

/// <summary>A row of the 'project-hidden' view: the owner's state for a led Linear project, keyed by its Linear key: whether it is hidden, its notes and its typed sources. A project never hidden or noted has no row (version 0).</summary>
/// <param name="Linear">The led Linear project ('linear:project/&lt;id&gt;').</param>
/// <param name="Hidden">Whether it is hidden now.</param>
/// <param name="Version">The card's version: one more per hide, unhide or led change.</param>
/// <param name="Sequence">The ledger sequence that last changed the row.</param>
/// <param name="Notes">The owner's notes, or null.</param>
/// <param name="Branches">The typed branch and branch-prefix sources (#4509), or null; a row stored before it reads as none.</param>
/// <param name="Items">The typed work-item id sources (#4509), or null.</param>
public sealed record ProjectHiddenRow(string Linear, bool Hidden, long Version, long Sequence, string? Notes = null, IReadOnlyList<BranchSource>? Branches = null, IReadOnlyList<string>? Items = null);
