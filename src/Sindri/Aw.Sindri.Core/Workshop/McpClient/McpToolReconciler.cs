namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Reconciles freshly listed MCP tools against pinned SHA-256 schema digests while ignoring untrusted readOnlyHint flags.</summary>
public static class McpToolReconciler
{
    /// <summary>Reconciles <paramref name="fresh"/> against <paramref name="pinned"/>, flagging any digest change as stale drift.</summary>
    /// <param name="pinned">Pinned tool approvals keyed by tool name.</param>
    /// <param name="fresh">Fresh tool definitions from tools/list.</param>
    /// <returns>Reconciled tool statuses and the list of drifted tool names.</returns>
    public static McpToolReconcileResult Reconcile(IReadOnlyDictionary<string, McpPinnedTool> pinned, IReadOnlyList<McpToolDefinition> fresh)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        ArgumentNullException.ThrowIfNull(fresh);
        var items = new List<McpToolReconcileItem>(fresh.Count);
        var drifted = new List<string>();
        foreach (var tool in fresh)
        {
            if (pinned.TryGetValue(tool.Name, out var existing) && !string.IsNullOrEmpty(existing.PinnedSchemaDigest))
            {
                var matches = string.Equals(existing.PinnedSchemaDigest, tool.SchemaDigest, StringComparison.Ordinal);
                items.Add(new McpToolReconcileItem(tool, Approved: matches, Stale: !matches, existing.PinnedSchemaDigest));
                if (!matches)
                {
                    drifted.Add(tool.Name);
                }
            }
            else
            {
                // why: readOnlyHint is untrusted server metadata and never auto-approves a tool
                items.Add(new McpToolReconcileItem(tool, Approved: false, Stale: false, PinnedSchemaDigest: null));
            }
        }

        return new McpToolReconcileResult(items, drifted);
    }
}
