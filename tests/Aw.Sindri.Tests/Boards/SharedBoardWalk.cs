using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Walks an event workflow of the shared board: conditions and `code` steps run for real; every other step
/// answers what the test gives it (nothing, when the test gives nothing). Answers the steps that ran, in order.
/// </summary>
internal static partial class SharedBoardWalk
{
    public static List<string> Run(JsonObject spec, Dictionary<string, JsonObject> answers)
    {
        var nodes = spec["nodes"]!.AsArray().Select(static n => n!.AsObject()).ToDictionary(static n => Text(n, "id"), StringComparer.Ordinal);
        List<string> ran = [];
        var next = new Queue<string>([nodes.Values.Single(static n => Text(n, "type") == "connection_event")["id"]!.GetValue<string>()]);
        while (next.TryDequeue(out var id))
        {
            ran.Add(id);
            var taken = Step(nodes[id], answers);
            foreach (var edge in spec["edges"]!.AsArray().Select(static e => e!.AsObject()))
            {
                if (string.Equals(Text(edge, "from"), id, StringComparison.Ordinal)
                    && (edge["output"] is null || string.Equals(Text(edge, "output"), taken, StringComparison.Ordinal)))
                {
                    next.Enqueue(Text(edge, "to"));
                }
            }
        }

        return ran;
    }

    private static string? Step(JsonObject node, Dictionary<string, JsonObject> answers)
    {
        var id = Text(node, "id");
        switch (Text(node, "type"))
        {
            case "condition":
                Assert.True(ConditionExpression.TryParse(Text(node["config"]!.AsObject(), "when"), out var when, out var error), error);
                return when!.Evaluate(name => Value(name, answers)) ? "true" : "false";
            case "code":
                // a setting of `none` leaves the input out, and the engine then hands the body null
                var input = node["config"]!["input"] is null
                    ? "null"
                    : JsonValue.Create(Reference.Replace(Text(node["config"]!.AsObject(), "input"), m => Printed(Value(m.Groups["name"].Value, answers)))).ToJsonString();
                var run = InProcessCodePort.Execute(Text(node["config"]!.AsObject(), "code"), input, TestContext.Current.CancellationToken);
                Assert.True(run.IsSuccess, run.IsError ? run.Error.ToString() : null);
                answers[id] = new JsonObject { ["result"] = JsonNode.Parse(run.Value) };
                return null;
            default:
                return null;
        }
    }

    private static JsonNode? Value(string name, Dictionary<string, JsonObject> answers)
    {
        var parts = name.Split('.');
        JsonNode? node = answers.GetValueOrDefault(parts[0]);
        foreach (var part in parts.Skip(1))
        {
            node = (node as JsonObject)?[part];
        }

        return node?.DeepClone();
    }

    private static string Printed(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node?.ToJsonString() ?? string.Empty;

    private static string Text(JsonObject node, string key) => Convert.ToString(node[key]?.GetValue<string>(), CultureInfo.InvariantCulture)!;

    [GeneratedRegex(@"\{\{(?<name>[A-Za-z0-9_.]+)\}\}", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Reference { get; }
}
