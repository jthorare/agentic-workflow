using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph;

/// <summary>
/// The inputs a workflow declares (issue 6774): the 'manual' step's 'inputs', a name to a type word ('string', 'number', 'boolean', 'object', 'array' or 'any'; a '?' at the end makes it
/// optional). A workflow_call's inputs are checked against it before anything starts. A workflow that declares none takes none.
/// </summary>
public static class WorkflowInputs
{
    private static readonly HashSet<string> _known = new(["string", "number", "boolean", "object", "array", "any"], StringComparer.Ordinal);

    /// <summary>The config field of the 'manual' step that declares the inputs.</summary>
    public const string Field = "inputs";

    private const string Types = "string, number, boolean, object, array or any, with '?' at the end when it may be left out";

    /// <summary>What is wrong with a declaration.</summary>
    /// <param name="declared">The 'manual' step's 'inputs' object.</param>
    /// <returns>One sentence per bad entry; empty when it reads.</returns>
    public static IReadOnlyList<string> DeclarationProblems(JsonObject declared)
    {
        ArgumentNullException.ThrowIfNull(declared);
        return [.. declared.Where(static d => Read(d.Value) is null).Select(static d => $"gives '{d.Key}' no type; write one of {Types}")];
    }

    /// <summary>The inputs a workflow declares.</summary>
    /// <param name="spec">The revision.</param>
    /// <returns>Each name, and whether a call must give it, in the author's order.</returns>
    public static IReadOnlyList<(string Name, bool Required)> Of(GraphSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return [.. Declared(spec).Select(static d => (d.Key, !d.Value.Optional))];
    }

    /// <summary>Why <paramref name="given"/> can't be the inputs of a run of <paramref name="spec"/>.</summary>
    /// <param name="spec">The revision that would run.</param>
    /// <param name="given">The inputs, by name.</param>
    /// <returns>Every wrong or missing name and the allowed ones, or null when the inputs fit.</returns>
    public static string? Refusal(GraphSpec spec, JsonObject given)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(given);
        var declared = Declared(spec);
        var problems = given.Where(g => !declared.ContainsKey(g.Key)).Select(static g => $"'{g.Key}' is not an input")
            .Concat(declared.Select(d => Problem(d.Key, d.Value, given[d.Key])).OfType<string>())
            .ToList();
        if (problems.Count == 0)
        {
            return null;
        }

        var allowed = declared.Count == 0
            ? "this workflow declares no inputs, so send none (fix: declare them as 'inputs' of its 'manual' step)"
            : "allowed: " + string.Join(", ", declared.Select(static d => $"{d.Key} ({d.Value.Type}{(d.Value.Optional ? ", optional" : string.Empty)})"));
        return $"{string.Join("; ", problems)}; {allowed}";
    }

    private static Dictionary<string, (string Type, bool Optional)> Declared(GraphSpec spec)
    {
        var config = spec.Nodes.FirstOrDefault(static n => string.Equals(n.Type, "manual", StringComparison.Ordinal))?.Config[Field] as JsonObject;
        return (config ?? []).Select(static d => (d.Key, Input: Read(d.Value))).Where(static d => d.Input is not null)
            .ToDictionary(static d => d.Key, static d => d.Input.GetValueOrDefault(), StringComparer.Ordinal);
    }

    private static (string Type, bool Optional)? Read(JsonNode? declared)
    {
        if (declared is not JsonValue value || !value.TryGetValue<string>(out var text))
        {
            return null;
        }

        var optional = text.EndsWith('?');
        var type = optional ? text[..^1] : text;
        return _known.Contains(type) ? (type, optional) : null;
    }

    private static string? Problem(string name, (string Type, bool Optional) input, JsonNode? value)
    {
        if (value is null)
        {
            return input.Optional ? null : $"'{name}' is missing";
        }

        var kind = value.GetValueKind();
        var fits = input.Type switch
        {
            "string" => kind == JsonValueKind.String,
            "number" => kind == JsonValueKind.Number,
            "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
            "object" => kind == JsonValueKind.Object,
            "array" => kind == JsonValueKind.Array,
            _ => true,
        };
        return fits ? null : $"'{name}' must be {(input.Type[0] is 'o' or 'a' ? "an" : "a")} {input.Type}";
    }
}
