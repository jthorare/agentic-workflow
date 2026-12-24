using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'invariant_gate' block: checks a command's output with exact assertions and no model. 'format' 'json' reads 'input' as JSON and the assertions name dotted paths ('summary.destroy == 0');
/// 'format' 'regex' matches 'pattern' once against 'input' and the assertions name its named groups. The node leaves by 'pass' when every assertion holds and by 'fail' otherwise.
/// Anything it can't read (input that is not JSON, a pattern that does not match or runs past 1000 ms, a missing path, input over 1 MB) is a 'fail' with the reason, never a pass.
/// </summary>
public sealed class InvariantGateBlock : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "invariant_gate";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal) { ["passed"] = "boolean", ["reason"] = "string", ["checked"] = "number" },
        ["pass", "fail"]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Check an invariant";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Logic;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("format", BlockFieldType.Text, Caption: "Input format", Choices: [new("json", "JSON"), new("regex", "Text with a regex")]),
        new("input", BlockFieldType.Text, Caption: "Text to check"),
        new("assertions", BlockFieldType.TextList, Caption: "Assertions"),
        new("pattern", BlockFieldType.Text, Required: false, Caption: "Regex with named groups"),
    ]);

    /// <inheritdoc />
    public string Example => """{"format":"regex","input":"{{plan.stdout}}","pattern":"(?<add>\\d+) to add, (?<change>\\d+) to change, (?<destroy>\\d+) to destroy","assertions":["destroy == 0"]}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        var format = ConfigValues.Text(config["format"]);
        if (format is not null && !ConfigValues.IsReference(format) && format is not ("json" or "regex"))
        {
            problems.Add(("format", $"is '{format}'; write json or regex"));
        }

        var isRegex = string.Equals(format, "regex", StringComparison.Ordinal);
        var pattern = ConfigValues.Text(config["pattern"]);
        if (isRegex && pattern is null)
        {
            problems.Add(("pattern", "a regex input needs a 'pattern' with named groups"));
        }

        var groups = pattern is not null && !ConfigValues.IsReference(pattern) ? CheckPattern(pattern, problems) : null;
        CheckAssertions(config, isRegex ? groups : null, isRegex, problems);
        return problems;
    }

    private static void CheckAssertions(JsonObject config, HashSet<string>? groups, bool isRegex, List<(string Field, string Problem)> problems)
    {
        foreach (var text in AssertionTexts(config).Where(static t => !ConfigValues.IsReference(t)))
        {
            var parsed = InvariantAssertion.Parse(text);
            if (parsed.IsError)
            {
                problems.Add(("assertions", parsed.Error.Message));
            }
            else if (isRegex && groups is not null && !groups.Contains(parsed.Value.Path, StringComparer.Ordinal))
            {
                problems.Add(("assertions", $"'{parsed.Value.Path}' is not a named group of the pattern ({string.Join(", ", groups)})"));
            }
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var format = ConfigValues.Text(context.Config["format"]);
        if (format is not ("json" or "regex"))
        {
            return Done(SindriErrors.GraphBlockFailed.With($"invariant_gate's 'format' is '{format}'; write json or regex"));
        }

        var assertions = new List<InvariantAssertion>();
        foreach (var text in AssertionTexts(context.Config))
        {
            var parsed = InvariantAssertion.Parse(text);
            if (parsed.IsError)
            {
                return Done(parsed.Error);
            }

            assertions.Add(parsed.Value);
        }

        if (assertions.Count == 0)
        {
            return Done(SindriErrors.GraphBlockFailed.With("invariant_gate needs at least one assertion"));
        }

        var input = ConfigValues.Text(context.Config["input"]) ?? string.Empty;
        var failures = input.StartsWith("(cut) ", StringComparison.Ordinal)
            ? ["the input was cut by its source (it starts with '(cut) '), so it can't be checked; make the command print less"]
            : input.Length > InvariantAssertion.MaxInput
            ? [$"the input is {input.Length.ToString(CultureInfo.InvariantCulture)} characters; the gate reads at most {InvariantAssertion.MaxInput.ToString(CultureInfo.InvariantCulture)}"]
            : string.Equals(format, "json", StringComparison.Ordinal) ? RunJson(input, assertions) : RunRegex(ConfigValues.Text(context.Config["pattern"]), input, assertions);
        return Done(Leave(failures, assertions.Count));
    }

    private static List<string> RunJson(string input, List<InvariantAssertion> assertions)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(input);
        }
        catch (JsonException e)   // boundary: the command printed something that is not JSON; the gate fails closed
        {
            return [$"the input is not JSON: {e.Message}"];
        }

        var failures = new List<string>();
        foreach (var assertion in assertions)
        {
            var (found, value) = InvariantAssertion.Walk(root, assertion.Path);
            if (!found)
            {
                failures.Add($"{assertion.Path} is not in the input");
            }
            else if (assertion.Check(value) is { } problem)
            {
                failures.Add(problem);
            }
        }

        return failures;
    }

    private static List<string> RunRegex(string? pattern, string input, List<InvariantAssertion> assertions)
    {
        if (string.IsNullOrEmpty(pattern) || pattern.Length > InvariantAssertion.MaxPattern)
        {
            return [$"the pattern is missing or longer than {InvariantAssertion.MaxPattern.ToString(CultureInfo.InvariantCulture)} characters"];
        }

        var match = InvariantAssertion.Match(pattern, input);
        if (match.IsError)
        {
            return [match.Error.Message];
        }

        var failures = new List<string>();
        foreach (var assertion in assertions)
        {
            var group = match.Value.Groups[assertion.Path];
            if (!group.Success)
            {
                failures.Add($"the group {assertion.Path} did not match");
            }
            else if (assertion.Check(JsonValue.Create(group.Value)) is { } problem)
            {
                failures.Add(problem);
            }
        }

        return failures;
    }

    private static HashSet<string>? CheckPattern(string pattern, List<(string Field, string Problem)> problems)
    {
        if (pattern.Length > InvariantAssertion.MaxPattern)
        {
            problems.Add(("pattern", $"is longer than {InvariantAssertion.MaxPattern.ToString(CultureInfo.InvariantCulture)} characters"));
            return null;
        }

        try
        {
            var regex = new Regex(pattern, RegexOptions.CultureInvariant, InvariantAssertion.RegexTimeout);
            return [.. regex.GetGroupNames().Where(static n => !int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out _))];
        }
        catch (ArgumentException e)   // boundary: the text is not a regex
        {
            problems.Add(("pattern", $"is not a regex: {e.Message}"));
            return null;
        }
    }

    private static IEnumerable<string> AssertionTexts(JsonObject config) =>
        config["assertions"] is JsonArray list ? list.Select(static i => ConfigValues.Text(i)).OfType<string>() : [];

    private static BlockResult Leave(List<string> failures, int count) => new(
        new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["passed"] = failures.Count == 0,
            ["reason"] = failures.Count == 0 ? string.Empty : string.Join("; ", failures),
            ["checked"] = count,
        },
        [failures.Count == 0 ? "pass" : "fail"]);

    private static ValueTask<Result<BlockResult>> Done(Result<BlockResult> result) => ValueTask.FromResult(result);
}
