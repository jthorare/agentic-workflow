using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.WorkflowDiff;

/// <summary>The graphs, steps and block catalog the workflow diff tests share.</summary>
internal static class DiffFixtures
{
    /// <summary>Knows the manual and schedule blocks; any other type is unknown to it.</summary>
    internal static IGraphBlockCatalog Catalog { get; } = new BlockCatalog(new ManualBlock(), new ScheduleBlock());

    internal static GraphNode Node(string id, string type = "manual", string? title = null, JsonObject? config = null, string? onFailure = null) =>
        new(NodeId.From(id), type, title, config ?? [], onFailure);

    internal static GraphEdge Edge(string from, string to, string? output = null) => new(NodeId.From(from), output, NodeId.From(to));

    internal static GraphSpec Spec(GraphNode[] nodes, params GraphEdge[] edges) =>
        new(Version: 1, "Morning check", Description: null, Concurrency: null, Resources: null, nodes, edges);

    private sealed class BlockCatalog(params IGraphBlockType[] blocks) : IGraphBlockCatalog
    {
        public IReadOnlyDictionary<string, IGraphBlockType> Types { get; } = blocks.ToDictionary(static b => b.Type, StringComparer.Ordinal);
    }
}
