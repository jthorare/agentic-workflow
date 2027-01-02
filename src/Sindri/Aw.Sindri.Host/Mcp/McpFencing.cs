using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// Fences the untrusted free text of a sindri_* result (API spec §8, "the same trust field and fencing as context_* results"):
/// each planned string is wrapped by the untrusted fence and its object gains a trust member set to "untrusted". Nothing
/// else changes, so structuredContent equals the HTTP body apart from those values and members.
/// </summary>
internal static class McpFencing
{
    // why: the host's AwJson writes with this encoder, so unplanned strings come out as they went in
    private static readonly JsonSerializerOptions _write = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Serializes <paramref name="value"/>, fences every field of <paramref name="plan"/>, and returns an HTTP JSON result.</summary>
    /// <typeparam name="T">The response type.</typeparam>
    /// <param name="value">The response payload.</param>
    /// <param name="json">The host's JSON options.</param>
    /// <param name="plan">What to fence.</param>
    /// <returns>The fenced JSON HTTP result.</returns>
    internal static IResult JsonResult<T>(T value, JsonSerializerOptions json, FencePlan plan)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(value, json));
        return TypedResults.Text(JsonFencing.Apply(document.RootElement, plan).GetRawText(), "application/json", Encoding.UTF8);
    }

    /// <summary>Serializes an array <paramref name="values"/>, fences every element with <paramref name="plan"/>, and returns an HTTP JSON array result.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="values">The elements.</param>
    /// <param name="json">The host's JSON options.</param>
    /// <param name="plan">What to fence on each element.</param>
    /// <returns>The fenced JSON array HTTP result.</returns>
    internal static IResult JsonArrayResult<T>(T[] values, JsonSerializerOptions json, FencePlan plan)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(values, json));
        var fenced = new JsonArray();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            fenced.Add(JsonNode.Parse(JsonFencing.Apply(element, plan).GetRawText()));
        }

        return TypedResults.Text(fenced.ToJsonString(_write), "application/json", Encoding.UTF8);
    }
}
