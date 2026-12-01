using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Features.GetWorkflow;

/// <summary>The mode label of a passed test, from the options its run row kept.</summary>
internal static class TestedMode
{
    /// <summary>The mode a test ran in.</summary>
    /// <param name="options">The run row's test options as JSON, or null.</param>
    /// <returns>'agents' when agents ran, else 'model' when the model ran, else 'fenced' (also for options that are missing or unreadable).</returns>
    internal static string Of(string? options)
    {
        if (options is null)
        {
            return "fenced";
        }

        try
        {
            var node = JsonNode.Parse(options);
            return Flag(node, "withAgents") ? "agents" : Flag(node, "withModel") ? "model" : "fenced";
        }
        catch (JsonException)   // boundary: options that are not the shape the test route writes read as a fenced test
        {
            return "fenced";
        }
    }

    private static bool Flag(JsonNode? node, string name) => node is JsonObject map && map[name] is JsonValue value && value.TryGetValue<bool>(out var on) && on;
}
