using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Diff;

/// <summary>A step both revisions have, with the settings that differ.</summary>
/// <param name="Id">The node id.</param>
/// <param name="Kind">The step's kind in the newer revision, in words.</param>
/// <param name="Title">The step's title in the newer revision, or null when it has none.</param>
/// <param name="Fields">What differs, in the editor's order: kind, title, on failure, then the settings; never empty.</param>
public sealed record DiffNodeChange(NodeId Id, string Kind, string? Title, IReadOnlyList<DiffField> Fields);
