using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A scope node missing a lens.</summary>
/// <param name="Node">The node.</param>
/// <param name="Missing">What is missing.</param>
/// <param name="Note">One line on what it does have, or null.</param>
public sealed record LensGap(NodeKey Node, IReadOnlyList<GapKind> Missing, string? Note);
