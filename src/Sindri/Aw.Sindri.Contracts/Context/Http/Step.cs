using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Step on the HTTP API.</summary>
public sealed record Step(NodeKey Node, IReadOnlyList<string> Path, IReadOnlyList<GraphEdge> Edges);
