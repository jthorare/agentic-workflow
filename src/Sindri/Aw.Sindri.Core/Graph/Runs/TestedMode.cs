using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>The mode label of a test run, from the options its run row kept.</summary>
public static class TestedMode
{
    /// <summary>The label of a test that ran neither the model nor agents.</summary>
    public const string Fenced = "fenced";

    /// <summary>The mode a test ran in.</summary>
    /// <param name="options">The run row's test options as JSON, or null.</param>
    /// <returns>'agents' when agents ran, else 'model' when the model ran, else 'fenced' (also for options that are missing or unreadable).</returns>
    public static string Of(string? options)
    {
        if (options is null)
        {
            return Fenced;
        }

        try
        {
            var node = JsonNode.Parse(options);
            return Flag(node, "withAgents") ? "agents" : Flag(node, "withModel") ? "model" : Fenced;
        }
        catch (JsonException)   // boundary: options that are not the shape the test route writes read as a fenced test
        {
            return Fenced;
        }
    }

    private static bool Flag(JsonNode? node, string name) => node is JsonObject map && map[name] is JsonValue value && value.TryGetValue<bool>(out var on) && on;
}
