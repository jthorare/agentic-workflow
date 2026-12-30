using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.McpClient;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

internal sealed partial class OutboundMcpClient
{
    private static void ParseToolsPage(JsonElement payload, List<McpToolDefinition> tools)
    {
        if (!payload.TryGetProperty("tools", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (ParseToolItem(item) is { } tool)
            {
                tools.Add(tool);
            }
        }
    }

    private static McpToolDefinition? ParseToolItem(JsonElement item)
    {
        if (!item.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var name = nameEl.GetString() ?? string.Empty;
        var description = ReadStringOrEmpty(item, "description");
        var schemaRaw = item.TryGetProperty("inputSchema", out var schemaEl) ? schemaEl.GetRawText() : "{}";
        return new McpToolDefinition(name, description, CanonicalJson.SchemaDigest(schemaRaw), ReadReadOnlyHint(item));
    }

    private static string ReadStringOrEmpty(JsonElement item, string property) =>
        item.TryGetProperty(property, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? string.Empty : string.Empty;

    private static bool ReadReadOnlyHint(JsonElement item) =>
        item.TryGetProperty("annotations", out var ann) && ann.ValueKind == JsonValueKind.Object
        && ann.TryGetProperty("readOnlyHint", out var ro) && ro.ValueKind == JsonValueKind.True;

    private static Result<OutboundMcpCallResult> ParseCallResult(string toolName, JsonElement result, string? sessionHeader)
    {
        if (result.TryGetProperty("isError", out var err) && err.ValueKind == JsonValueKind.True)
        {
            return SindriErrors.WorkshopMcpCallFailed.With($"MCP tool '{toolName}' returned isError");
        }

        var sb = new StringBuilder();
        if (result.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
        {
            foreach (var block in content.EnumerateArray())
            {
                if (block.TryGetProperty("text", out var textEl) && textEl.ValueKind == JsonValueKind.String)
                {
                    _ = sb.Append(textEl.GetString());
                }
            }
        }

        var structured = result.TryGetProperty("structuredContent", out var structuredEl) && structuredEl.ValueKind != JsonValueKind.Null
            ? structuredEl.GetRawText()
            : null;
        return new OutboundMcpCallResult(toolName, sb.ToString(), structured, sessionHeader);
    }

    private static bool IsJsonObject(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
