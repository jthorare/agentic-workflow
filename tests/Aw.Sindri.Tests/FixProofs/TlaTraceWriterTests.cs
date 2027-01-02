using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Testing.FixProofs;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The trace a test writes for TLC: one checked line per step, and nothing at all without a folder.</summary>
[Lane(TestLane.Unit)]
public sealed class TlaTraceWriterTests
{
    private const string Spec = "ProofDeliveryGate";

    [Fact]
    public void Steps_are_lines_of_the_schema_format()
    {
        using var home = new TempHome();
        var trace = TlaTraceWriter.Start(Spec, "merge-proven", home.Path);
        var card = trace.Alias("c", "crd-a");

        trace.Step("Init", () => new JsonObject { ["cardState"] = new JsonObject { [card] = "Open" } });
        trace.Step("MergeCard", () => new JsonObject { ["cardState"] = new JsonObject { [card] = "Merged" }, ["mainFormalOk"] = false });

        Assert.Equal(
            [
                """{"schema":"sindri-trace/v1","spec":"ProofDeliveryGate","scenario":"merge-proven","step":1,"action":"Init","state":{"cardState":{"c1":"Open"}}}""",
                """{"schema":"sindri-trace/v1","spec":"ProofDeliveryGate","scenario":"merge-proven","step":2,"action":"MergeCard","state":{"cardState":{"c1":"Merged"},"mainFormalOk":false}}""",
            ],
            File.ReadAllLines(FileOf(home, "merge-proven")));
    }

    [Fact]
    public void A_second_start_replaces_the_scenarios_file()
    {
        using var home = new TempHome();
        TlaTraceWriter.Start(Spec, "again", home.Path).Step("Init", static () => Board("ProvenClosed"));
        TlaTraceWriter.Start(Spec, "again", home.Path).Step("Init", static () => Board("Open"));

        Assert.Contains("\"Open\"", Assert.Single(File.ReadAllLines(FileOf(home, "again"))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_folder_a_step_does_not_even_read_the_state(string? folder)
    {
        var trace = TlaTraceWriter.Start(Spec, "off", folder);

        trace.Step("MergeCard", static () => throw new InvalidOperationException("the state was read"));

        Assert.Equal("c1", trace.Alias("c", "crd-a"));
    }

    [Fact]
    public void An_alias_counts_per_kind_in_the_order_ids_are_first_named()
    {
        var trace = TlaTraceWriter.Start(Spec, "alias", folder: null);
        var commit = new string('a', 40);

        Assert.Equal("h1", trace.Alias("h", commit));
        Assert.Equal("c1", trace.Alias("c", "crd-z"));
        Assert.Equal("h2", trace.Alias("h", new string('b', 40)));
        Assert.Equal("h1", trace.Alias("h", commit.ToUpperInvariant()));
        _ = Assert.Throws<ArgumentException>(() => trace.Alias("c1", "crd-a"));
    }

    [Theory]
    [InlineData("LET")]
    [InlineData("WF_x")]
    [InlineData("SF_x")]
    [InlineData("1st")]
    [InlineData("a b")]
    [InlineData("x |-> 1")]
    [InlineData("name\n")]
    [InlineData("")]
    public void A_name_that_is_TLA_text_is_refused_everywhere(string name)
    {
        using var home = new TempHome();
        var trace = TlaTraceWriter.Start(Spec, "names", home.Path);

        _ = Assert.Throws<ArgumentException>(() => TlaTraceWriter.Start(name, "names", home.Path));
        _ = Assert.Throws<ArgumentException>(() => trace.Step(name, static () => Board("Open")));
        _ = Assert.Throws<ArgumentException>(() => trace.Step("Init", () => new JsonObject { [name] = 1 }));
        _ = Assert.Throws<ArgumentException>(() => trace.Step("Init", () => new JsonObject { ["needsYou"] = new JsonObject { [name] = true } }));
        Assert.Empty(File.ReadAllText(FileOf(home, "names")));
    }

    [Theory]
    [InlineData("../out")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    public void A_scenario_stays_in_its_folder(string scenario)
    {
        using var home = new TempHome();

        _ = Assert.Throws<ArgumentException>(() => TlaTraceWriter.Start(Spec, scenario, home.Path));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("1.5")]
    [InlineData("2147483648")]
    [InlineData("\"caf\\u00e9\"")]
    [InlineData("\"a\\nb\"")]
    [InlineData("\"\\u202e\"")]
    [InlineData("{}")]
    [InlineData("{\"a\":{\"b\":{\"c\":1}}}")]
    public void A_value_the_model_cannot_hold_is_refused(string json)
    {
        using var home = new TempHome();
        var trace = TlaTraceWriter.Start(Spec, "values", home.Path);

        _ = Assert.Throws<ArgumentException>(() => trace.Step("Init", () => new JsonObject { ["x"] = JsonNode.Parse(json) }));
    }

    [Fact]
    public void Sizes_end_where_the_schema_ends_them()
    {
        using var home = new TempHome();
        var trace = TlaTraceWriter.Start(Spec, "sizes", home.Path);

        trace.Step("Init", static () => new JsonObject { ["text"] = new string('a', 256), ["list"] = Numbers(64), ["deep"] = new JsonObject { ["c1"] = new JsonObject { ["h1"] = -int.MaxValue } } });

        _ = Assert.Throws<ArgumentException>(() => trace.Step("Next", static () => new JsonObject { ["text"] = new string('a', 257) }));
        _ = Assert.Throws<ArgumentException>(() => trace.Step("Next", static () => new JsonObject { ["list"] = Numbers(65) }));
        _ = Assert.Throws<ArgumentException>(() => trace.Step("Next", static () => new JsonObject(Enumerable.Range(0, 33).Select(static i => KeyValuePair.Create<string, JsonNode?>("k" + i.ToString(CultureInfo.InvariantCulture), i)))));
    }

    [Fact]
    public void Init_is_the_first_step_and_only_the_first()
    {
        using var home = new TempHome();
        var trace = TlaTraceWriter.Start(Spec, "order", home.Path);

        _ = Assert.Throws<InvalidOperationException>(() => trace.Step("CloseBoard", static () => Board("ProvenClosed")));
        trace.Step("Init", static () => Board("Open"));
        _ = Assert.Throws<InvalidOperationException>(() => trace.Step("Init", static () => Board("Open")));
    }

    [Fact]
    public void A_trace_stops_at_its_limits()
    {
        using var home = new TempHome();
        var many = TlaTraceWriter.Start(Spec, "many", home.Path);
        many.Step("Init", static () => Board("Open"));
        for (var step = 2; step <= TlaTraceWriter.MaxSteps; step++)
        {
            many.Step("CheckMain", static () => Board("Open"));
        }

        _ = Assert.Throws<InvalidOperationException>(() => many.Step("CheckMain", static () => Board("Open")));
        Assert.Equal(TlaTraceWriter.MaxSteps, File.ReadAllLines(FileOf(home, "many")).Length);

        var big = TlaTraceWriter.Start(Spec, "big", home.Path);
        big.Step("Init", Full);
        _ = Assert.Throws<InvalidOperationException>(() =>
        {
            for (var step = 2; step <= TlaTraceWriter.MaxSteps; step++)
            {
                big.Step("CheckMain", Full);
            }
        });
        Assert.InRange(new FileInfo(FileOf(home, "big")).Length, 1, TlaTraceWriter.MaxFileBytes);
    }

    // why: a Swift test writes the same format from the schema, so the two lists must not part
    [Fact]
    public void The_schema_names_the_same_format_and_words()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(Library.LibraryValidateTests.RepoRoot(), "schemas", "sindri-trace.v1.schema.json")))!; // why: the file is a JSON object

        Assert.Equal(TlaTraceWriter.Format, (string?)schema["properties"]?["schema"]?["const"]);
        Assert.Equal(TlaTraceWriter.MaxSteps, (int?)schema["properties"]?["step"]?["maximum"]);
        Assert.Equal(TlaTraceWriter.Reserved.Order(StringComparer.Ordinal), schema["$defs"]?["reserved"]?["enum"]?.AsArray().Select(static word => (string?)word), StringComparer.Ordinal);
    }

    private static string FileOf(TempHome home, string scenario) => Path.Combine(home.Path, Spec, scenario + ".trace.jsonl");

    private static JsonObject Board(string state) => new() { ["boardState"] = state };

    private static JsonArray Numbers(int count) => new([.. Enumerable.Range(0, count).Select(static i => (JsonNode)i)]);

    private static JsonObject Full() => new() { ["list"] = new JsonArray([.. Enumerable.Range(0, 64).Select(static _ => (JsonNode)new string('a', 256))]) };
}
