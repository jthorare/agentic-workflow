using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Interpolation;

namespace Aw.Sindri.Features.GetWorkflow;

/// <summary>What a revision reads from the payload it is started with (issue 6397).</summary>
/// <param name="Names">Each field some step reads as <c language="text">trigger.payload.name</c>, the first level only, each once, sorted.</param>
/// <param name="Whole">True when a step reads the whole payload, so it may use fields that <paramref name="Names"/> does not show.</param>
internal sealed record PayloadReads(IReadOnlyList<string> Names, bool Whole)
{
    private const string Payload = "trigger.payload";

    public static PayloadReads Of(GraphSpec spec)
    {
        var references = spec.Nodes.SelectMany(References).ToList();
        var names = references.Where(static r => r.StartsWith(Payload + ".", StringComparison.Ordinal))
            .Select(static r => r[(Payload.Length + 1)..].Split('.', '[')[0])
            .Where(static name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        return new PayloadReads([.. names], references.Exists(static r => string.Equals(r, "trigger", StringComparison.Ordinal) || string.Equals(r, Payload, StringComparison.Ordinal)));
    }

    // why: the same text the graph validator reads references from: a code body is a program, and a condition names its references without braces
    private static IEnumerable<string> References(GraphNode node) =>
        node.Config.SelectMany(IEnumerable<string> (field) =>
        {
            if (Is(node, "code") && string.Equals(field.Key, "code", StringComparison.Ordinal))
            {
                return [];
            }

            var condition = Is(node, "condition") && string.Equals(field.Key, "when", StringComparison.Ordinal);
            return Strings(field.Value).SelectMany(text => condition ? Condition(text) : Template.References(text));
        });

    private static bool Is(GraphNode node, string type) => string.Equals(node.Type, type, StringComparison.Ordinal);

    private static IReadOnlyList<string> Condition(string text) =>
        ConditionExpression.TryParse(text, out var expression, out _) ? expression!.References : [];   // why: TryParse sets the expression when it returns true

    private static IEnumerable<string> Strings(JsonNode? node) => node switch
    {
        JsonObject found => found.SelectMany(static p => Strings(p.Value)),
        JsonArray list => list.SelectMany(Strings),
        JsonValue value when value.TryGetValue<string>(out var text) => [text],
        _ => [],
    };
}
