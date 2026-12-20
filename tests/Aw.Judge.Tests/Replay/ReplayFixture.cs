using System.Text.Json.Nodes;

namespace Aw.Judge.Tests.Replay;

/// <summary>One sanitized archetype from a gate's JSONL fixture (tests/Aw.Judge.Tests/Replay/Fixtures).</summary>
/// <param name="Id">The case id.</param>
/// <param name="Gate">The gate's question name ('trait-check' for the trait gate).</param>
/// <param name="Archetype">The kind of real event it stands for.</param>
/// <param name="Input">The gate's input, as the hook sends it.</param>
/// <param name="Expected">The calibrated decision: a string, or for trait-check the list of trait names that should be reported ('none' when nothing).</param>
/// <param name="MaxPreRuleMs">The ceiling for the pre-rule's own run time.</param>
/// <param name="Stub">The stubbed model answer; null for trait-check, which stubs per-trait probabilities in the input.</param>
internal sealed record ReplayFixture(string Id, string Gate, string Archetype, JsonObject Input, string Expected, double MaxPreRuleMs, StubModel? Stub)
{
    /// <summary>Reads every case of one gate's fixture file.</summary>
    /// <param name="gate">The gate name.</param>
    /// <returns>The cases in file order.</returns>
    public static IReadOnlyList<ReplayFixture> Load(string gate) =>
        [.. File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Replay", "Fixtures", gate + ".jsonl"))
            .Where(static line => line.Length > 0)
            .Select(Parse)];

    private static readonly string[] _gates = ["wake-gate", "ask-check", "brief-scope", "trait-check"];

    /// <summary>Every fixture line, raw, for the redaction check.</summary>
    /// <returns>All lines of all four files.</returns>
    public static IReadOnlyList<string> AllLines() =>
        [.. _gates
            .SelectMany(gate => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Replay", "Fixtures", gate + ".jsonl")))
            .Where(static line => line.Length > 0)];

    private static ReplayFixture Parse(string line)
    {
        var node = JsonNode.Parse(line)!.AsObject();
        var stub = node["stubModel"] is JsonObject model ? new StubModel((string)model["decision"]!, (double)model["confidence"]!) : null;
        var expected = node["expected"] is JsonArray names ? string.Join(',', names.Select(static n => (string)n!)) : (string)node["expected"]!;
        return new ReplayFixture(
            (string)node["id"]!,
            (string)node["gate"]!,
            (string)node["archetype"]!,
            node["input"]!.AsObject(),
            expected,
            node["maxPreRuleMs"] is { } ms ? (double)ms : 0,
            stub);
    }
}
