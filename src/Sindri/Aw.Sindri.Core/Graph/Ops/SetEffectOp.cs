using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Ops;

/// <summary>Sets a node's 'effect', or takes it away when <paramref name="Effect"/> is null. The member must be written, null included, so an op that forgets it never clears a word.</summary>
/// <param name="Node">The node.</param>
/// <param name="Effect">A <see cref="GraphEffect"/> word, or null for the block's own.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetEffectOp(
    [property: JsonRequired] NodeId Node,
    [property: JsonRequired] string? Effect) : GraphOp;
