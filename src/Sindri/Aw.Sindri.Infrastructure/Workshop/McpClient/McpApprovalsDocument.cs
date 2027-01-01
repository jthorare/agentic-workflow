namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>On-disk JSON envelope for persisted outbound MCP server approvals.</summary>
/// <param name="Version">Schema version (1).</param>
/// <param name="Servers">Persisted server approval rows.</param>
internal sealed record McpApprovalsDocument(int Version, IReadOnlyList<McpApprovalRow> Servers);
