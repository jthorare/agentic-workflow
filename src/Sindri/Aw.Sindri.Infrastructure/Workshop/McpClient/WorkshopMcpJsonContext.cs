using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Source-generated JSON context for Workshop outbound MCP approvals and tool state persistence.</summary>
[JsonSerializable(typeof(McpApprovalsDocument))]
[JsonSerializable(typeof(McpApprovalRow))]
[JsonSerializable(typeof(McpPinnedToolRow))]
internal sealed partial class WorkshopMcpJsonContext : JsonSerializerContext;
