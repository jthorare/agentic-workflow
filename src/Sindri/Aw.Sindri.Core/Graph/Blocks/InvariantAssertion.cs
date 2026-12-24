using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// One 'invariant_gate' assertion, written '&lt;path&gt; &lt;op&gt; &lt;value&gt;' such as 'summary.destroy == 0'. The path is a dotted JSON path ('$.a.b[0].c' or 'a.b[0].c') for a json input and a named group for a regex input.
/// The operators are '==', '!=', '&lt;', '&lt;=', '&gt;' and '&gt;='. The value is a number, 'true', 'false', 'null', a "quoted text" or bare text; the ordering operators need numbers on both sides.
/// Everything here is deterministic and fails closed: a path that is not there, a value of the wrong kind or a regex that runs past its limit is a failed assertion, never a pass.
/// </summary>
internal sealed record InvariantAssertion(string Path, string Op, string Expected)
{
    /// <summary>The longest input the gate reads; a longer one fails the gate.</summary>
    internal const int MaxInput = 1_000_000;

    /// <summary>The longest regex the gate compiles.</summary>
    internal const int MaxPattern = 500;

    /// <summary>The time one regex match may take.</summary>
    internal static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(1000);

    private static readonly char[] _operatorStarts = ['=', '!', '<', '>'];

    private static readonly string[] _ordering = ["<", "<=", ">", ">="];

    /// <summary>Reads one assertion.</summary>
    /// <param name="text">The assertion text.</param>
    /// <returns>The assertion, or what is wrong with the text.</returns>
    internal static Result<InvariantAssertion> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var at = text.IndexOfAny(_operatorStarts);
        if (at <= 0)
        {
            return Bad(text);
        }

        var op = OperatorAt(text.AsSpan(at));
        var path = text[..at].Trim();
        var expected = op is null ? string.Empty : text[(at + op.Length)..].Trim();
        return op is null || path.Length == 0 || expected.Length == 0 ? Bad(text) : new InvariantAssertion(path, op, expected);
    }

    private static string? OperatorAt(ReadOnlySpan<char> rest) => rest switch
    {
        ['=', '=', ..] => "==",
        ['!', '=', ..] => "!=",
        ['<', '=', ..] => "<=",
        ['>', '=', ..] => ">=",
        ['<', ..] => "<",
        ['>', ..] => ">",
        _ => null,
    };

    /// <summary>Evaluates the assertion against a value that was found.</summary>
    /// <param name="actual">The value: a JSON value, or the text of a regex group.</param>
    /// <returns>Null when it holds, else why it does not.</returns>
    internal string? Check(JsonNode? actual)
    {
        var literal = Literal(Expected);
        if (_ordering.Contains(Op, StringComparer.Ordinal) || literal is double)
        {
            return Compare(actual, literal);
        }

        var same = string.Equals(Show(actual), Show(literal), StringComparison.Ordinal);
        return same == string.Equals(Op, "==", StringComparison.Ordinal) ? null : $"{Path} {Op} {Expected} does not hold: it is {Show(actual)}";
    }

    /// <summary>Walks a dotted JSON path.</summary>
    /// <param name="root">The parsed input.</param>
    /// <param name="path">The path.</param>
    /// <returns>The value, or null when the path leads nowhere.</returns>
    internal static (bool Found, JsonNode? Value) Walk(JsonNode? root, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var node = root;
        var trimmed = path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : path == "$" ? string.Empty : path;
        foreach (var step in trimmed.Length == 0 ? [] : trimmed.Split('.'))
        {
            var (found, next) = Step(node, step);
            if (!found)
            {
                return (false, null);
            }

            node = next;
        }

        return (true, node);
    }

    // One dotted step such as 'items[0][1]': the property, then each index.
    private static (bool Found, JsonNode? Value) Step(JsonNode? from, string step)
    {
        var bracket = step.IndexOf('[', StringComparison.Ordinal);
        var name = bracket >= 0 ? step[..bracket] : step;
        var indexes = new List<int>();
        if (bracket >= 0 && !Indexes(step[bracket..], indexes))
        {
            return (false, null);
        }

        var node = from;
        if (name.Length > 0 && (node is not JsonObject obj || !obj.TryGetPropertyValue(name, out node)))
        {
            return (false, null);
        }

        foreach (var index in indexes)
        {
            if (node is not JsonArray list || index >= list.Count)
            {
                return (false, null);
            }

            node = list[index];
        }

        return (true, node);
    }

    /// <summary>Reads a named group of a regex match, with the match's timeout.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="input">The text.</param>
    /// <returns>The match, or why none can be had.</returns>
    internal static Result<Match> Match(string pattern, string input)
    {
        try
        {
            var found = new Regex(pattern, RegexOptions.CultureInvariant, RegexTimeout).Match(input);
            return found.Success ? found : SindriErrors.GraphBlockFailed.With("the pattern did not match the input");
        }
        catch (RegexMatchTimeoutException)   // boundary: the pattern ran past its limit; the gate fails closed
        {
            return SindriErrors.GraphBlockFailed.With("the pattern ran longer than 1000 ms");
        }
        catch (ArgumentException e)   // boundary: the pattern is not a regex
        {
            return SindriErrors.GraphBlockFailed.With($"the pattern is not a regex: {e.Message}");
        }
    }

    private static bool Indexes(string text, List<int> into)
    {
        var rest = text;
        while (rest.Length > 0)
        {
            var close = rest.IndexOf(']', StringComparison.Ordinal);
            if (rest[0] != '[' || close < 2 || !int.TryParse(rest.AsSpan(1, close - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            {
                return false;
            }

            into.Add(index);
            rest = rest[(close + 1)..];
        }

        return true;
    }

    private string? Compare(JsonNode? actual, object? literal)
    {
        if (literal is not double expected)
        {
            return $"{Path} {Op} {Expected}: the value to compare with is not a number";
        }

        if (Number(actual) is not { } value)
        {
            return $"{Path} {Op} {Expected} does not hold: it is {Show(actual)}, not a number";
        }

        var holds = Op switch
        {
            "==" => value == expected,
            "!=" => value != expected,
            "<" => value < expected,
            "<=" => value <= expected,
            ">" => value > expected,
            _ => value >= expected,
        };
        return holds ? null : $"{Path} {Op} {Expected} does not hold: it is {Show(actual)}";
    }

    private static double? Number(JsonNode? node) => node is JsonValue v
        ? v.TryGetValue<double>(out var d) ? d
            : v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null
        : null;

    // A number, a bool, null (the string "null" cannot be told apart from it, which is the point of writing null) or text.
    private static object? Literal(string text)
    {
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            return text[1..^1];
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number
            : string.Equals(text, "true", StringComparison.Ordinal) ? true
            : string.Equals(text, "false", StringComparison.Ordinal) ? false
            : string.Equals(text, "null", StringComparison.Ordinal) ? null : text;
    }

    private static string Show(object? value) => value switch
    {
        null => "null",
        bool b => b ? "true" : "false",
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static string Show(JsonNode? node) => node is null ? "null" : ShowNode(node);

    private static string ShowNode(JsonNode node) => node is JsonValue v
        ? v.TryGetValue<string>(out var text) ? text : v.TryGetValue<double>(out var number) ? number.ToString("R", CultureInfo.InvariantCulture) : v.ToJsonString()
        : node.ToJsonString();

    private static Error Bad(string text) =>
        SindriErrors.GraphBlockFailed.With($"'{text}' is not an assertion; write '<path> <op> <value>' with == != < <= > or >=, such as 'summary.destroy == 0'");
}
