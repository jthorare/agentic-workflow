using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>Shared MCP test helpers for asserting error codes and verifying untrusted text never leaks outside &lt;untrusted&gt; fences.</summary>
internal static class McpFenceAssertions
{
    /// <summary>Removes every &lt;untrusted ...&gt;...&lt;/untrusted&gt; span; what remains is text outside any fence.</summary>
    internal static string OutsideFences(string text)
    {
        var kept = new StringBuilder();
        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf("<untrusted", at, StringComparison.Ordinal);
            var close = open < 0 ? -1 : text.IndexOf("</untrusted>", open, StringComparison.Ordinal);
            if (close < 0)
            {
                _ = kept.Append(text, at, text.Length - at);
                break;
            }

            _ = kept.Append(text, at, open - at);
            at = close + "</untrusted>".Length;
        }

        return kept.ToString();
    }

    /// <summary>Asserts that <paramref name="canary"/> never appears outside an &lt;untrusted&gt; fence in text blocks or structured content.</summary>
    internal static void AssertNoCanaryOutsideAFence(CallToolResult result, string canary)
    {
        foreach (var block in result.Content.OfType<TextContentBlock>())
        {
            Assert.DoesNotContain(canary, OutsideFences(block.Text), StringComparison.Ordinal);
        }

        if (result.StructuredContent is { } content)
        {
            Walk(content, canary);
        }
    }

    /// <summary>Reads the SND/GRAPH error code from a failed MCP tool call's structured content.</summary>
    internal static string? Code(CallToolResult result) =>
        result.StructuredContent is { } s && s.TryGetProperty("code", out var code) ? code.GetString() : null;

    private static void Walk(JsonElement node, string canary)
    {
        if (node.ValueKind == JsonValueKind.String)
        {
            Assert.DoesNotContain(canary, OutsideFences(node.GetString()!), StringComparison.Ordinal);
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                Walk(item, canary);
            }
        }
        else if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var member in node.EnumerateObject())
            {
                Walk(member.Value, canary);
            }
        }
    }
}
