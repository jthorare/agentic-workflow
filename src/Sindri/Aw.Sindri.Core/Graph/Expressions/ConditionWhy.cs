using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Graph.Expressions;

/// <summary>
/// Says in product words why a condition is false ('repo is not acme/api'). It runs the same <see cref="Evaluator"/> the trigger runs, one part of the tree at a time, and
/// words the first part that is false; it never decides a match by itself.
/// </summary>
internal static class ConditionWhy
{
    private const string Prefix = "trigger.";
    private const string Generic = "the filter is not true for this event";

    /// <summary>The reason the tree is false, or null when it is true.</summary>
    /// <param name="root">The parsed tree.</param>
    /// <param name="resolve">Reads a reference's value.</param>
    /// <returns>The reason, or null when the tree holds.</returns>
    internal static string? Of(Evaluator.Node root, Func<string, JsonNode?> resolve)
    {
        if (Evaluator.IsTrue(root, resolve))
        {
            return null;
        }

        return Reason(root, resolve);
    }

    private static string Reason(Evaluator.Node node, Func<string, JsonNode?> resolve) => node switch
    {
        // why: an 'and' is false at its first false part, so that part is the reason
        Evaluator.And a => Evaluator.IsTrue(a.Left, resolve) ? Reason(a.Right, resolve) : Reason(a.Left, resolve),
        // why: an 'or' is false only when every part is
        Evaluator.Or o => Reason(o.Left, resolve) + " and " + Reason(o.Right, resolve),
        Evaluator.Compare c => Compared(c),
        Evaluator.Exists e => Name(e.Name) + " is missing",
        Evaluator.Not { Operand: Evaluator.Exists e } => Name(e.Name) + " is there",
        Evaluator.Reference r => Name(r.Name) + " is empty",
        _ => Generic,
    };

    private static string Compared(Evaluator.Compare c)
    {
        var left = Operand(c.Left);
        var right = Operand(c.Right);
        return c.Op switch
        {
            Tokenizer.Kind.Eq => $"{left} is not {right}",
            Tokenizer.Kind.Ne => $"{left} is {right}",
            Tokenizer.Kind.Lt => $"{left} is not below {right}",
            Tokenizer.Kind.Le => $"{left} is above {right}",
            Tokenizer.Kind.Gt => $"{left} is not above {right}",
            Tokenizer.Kind.Ge => $"{left} is below {right}",
            _ => Generic,
        };
    }

    private static string Operand(Evaluator.Node node) => node switch
    {
        Evaluator.Reference r => Name(r.Name),
        Evaluator.Literal { Value: null } => "empty",
        Evaluator.Literal { Value: JsonValue v } when v.TryGetValue<string>(out var text) => text,
        Evaluator.Literal l => l.Value!.ToJsonString(),
        _ => "the value",
    };

    private static string Name(string reference) => reference.StartsWith(Prefix, StringComparison.Ordinal) ? reference[Prefix.Length..] : reference;
}
