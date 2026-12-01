using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Diff;

/// <summary>A step that one revision has and the other lacks.</summary>
/// <param name="Id">The node id.</param>
/// <param name="Kind">The step's kind in words (the block's title, such as 'Schedule'); the raw type when no block is known.</param>
/// <param name="Title">The step's own title, or null when it has none.</param>
public sealed record DiffNode(NodeId Id, string Kind, string? Title);
