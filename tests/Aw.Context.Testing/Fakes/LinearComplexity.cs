using System.Text.Json.Nodes;

namespace Aw.Context.Testing.Fakes;

/// <summary>
/// What a query costs as Linear counts it (linear.app/developers/rate-limiting): 0.1 a property, 1 an object, and a list (a field with 'nodes')
/// multiplies what one node costs by its 'first', 50 when none is given; the sum is rounded up. Linear refuses a query over <see cref="Max"/>.
/// This is an estimate from the published rule, and it counts some queries higher than Linear does: a refusal here is caution, not proof.
/// </summary>
public static class LinearComplexity
{
    /// <summary>The most one query may cost.</summary>
    public const int Max = 10_000;

    private const int DefaultFirst = 50;

    /// <summary>The points of one operation.</summary>
    /// <param name="query">The operation's GraphQL text.</param>
    /// <param name="variables">The variables sent with it.</param>
    /// <returns>Its points.</returns>
    public static int Points(string query, JsonObject? variables) => Points(GraphQlReader.Read(query, variables, allowMutation: true, allowObjects: true).Fields);

    internal static void Refuse(IReadOnlyList<GraphQlField> fields)
    {
        if (Points(fields) > Max)
        {
            throw new FakeRequestException(400, "INPUT_ERROR", "Query too complex");
        }
    }

    private static int Points(IReadOnlyList<GraphQlField> fields) => (int)Math.Ceiling(Math.Round(fields.Sum(Cost), 1, MidpointRounding.ToEven));

    private static double Cost(GraphQlField field)
    {
        if (field.Selections is not { } selections)
        {
            return 0.1;
        }

        if (selections.FirstOrDefault(static f => f.Name == "nodes")?.Selections is not { } node)
        {
            return 1 + selections.Sum(Cost);
        }

        var first = field.Arguments.GetValueOrDefault("first") is JsonValue v && v.TryGetValue<int>(out var asked) ? asked : DefaultFirst;
        return (first * (1 + node.Sum(Cost))) + selections.Where(static f => f.Name != "nodes").Sum(Cost);
    }
}
