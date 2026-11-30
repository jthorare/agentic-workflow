using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Projects.Sources;

namespace Aw.Sindri.Features.AttachProject;

/// <summary>What <see cref="AttachProjectLookup"/> found for an attach.</summary>
/// <param name="Key">The stored Linear project's key; null for a hand-made project.</param>
/// <param name="Title">The stored Linear project's title; null for a hand-made project.</param>
/// <param name="Led">Whether the owner leads that project, so it is on the page already.</param>
/// <param name="Attached">The projects attached now.</param>
/// <param name="LedNotes">The notes the owner wrote on the project while it was led (the hide row's), or null.</param>
/// <param name="LedBranches">The typed branches the owner set while it was led (#4509), or null.</param>
/// <param name="LedItems">The typed work items the owner set while it was led (#4509), or null.</param>
internal sealed record AttachContext(string? Key, string? Title, bool Led, IReadOnlyList<ProjectAttachedRow> Attached, string? LedNotes = null, IReadOnlyList<BranchSource>? LedBranches = null, IReadOnlyList<string>? LedItems = null);
