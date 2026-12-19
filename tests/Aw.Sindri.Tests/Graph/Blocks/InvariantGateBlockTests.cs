using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'invariant_gate' block: exact assertions on JSON or named regex groups, no model, and it fails closed on anything it can't read.</summary>
[Lane(TestLane.Unit)]
public sealed class InvariantGateBlockTests
{
    private const string Plan = @"(?<add>\d+) to add, (?<change>\d+) to change, (?<destroy>\d+) to destroy";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(string Branch, bool Passed, string Reason)> Run(JsonObject config)
    {
        var result = await new InvariantGateBlock().Execute(BlockFakes.Context(config), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return (Assert.Single(result.Value.Taken), result.Value.Outputs["passed"]!.GetValue<bool>(), result.Value.Outputs["reason"]!.GetValue<string>());
    }

    private static JsonObject Regex(string input, params string[] assertions) =>
        new() { ["format"] = "regex", ["input"] = input, ["pattern"] = Plan, ["assertions"] = new JsonArray([.. assertions.Select(static a => (JsonNode)a)]) };

    private static JsonObject Json(string input, params string[] assertions) =>
        new() { ["format"] = "json", ["input"] = input, ["assertions"] = new JsonArray([.. assertions.Select(static a => (JsonNode)a)]) };

    [Fact]
    public async Task A_terraform_plan_with_no_destroys_takes_pass()
    {
        var (branch, passed, reason) = await Run(Regex("Plan: 2 to add, 1 to change, 0 to destroy.", "destroy == 0", "add >= 1"));

        Assert.Equal(("pass", true, string.Empty), (branch, passed, reason));
    }

    [Fact]
    public async Task A_terraform_plan_with_a_destroy_takes_fail_and_says_which_assertion()
    {
        var (branch, passed, reason) = await Run(Regex("Plan: 2 to add, 1 to change, 3 to destroy.", "destroy == 0"));

        Assert.Equal(("fail", false), (branch, passed));
        Assert.Contains("destroy == 0 does not hold: it is 3", reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Plan: 2 to add, 1 to chan")]
    [InlineData("No changes. Your infrastructure matches the configuration.")]
    public async Task Output_the_pattern_can_not_read_fails_closed_without_throwing(string input)
    {
        var (branch, passed, _) = await Run(Regex(input, "destroy == 0"));

        Assert.Equal(("fail", false), (branch, passed));
    }

    [Fact]
    public async Task A_regex_that_runs_past_its_limit_fails_closed()
    {
        var config = new JsonObject
        {
            ["format"] = "regex",
            ["input"] = new string('a', 40) + "!",
            ["pattern"] = "^(?<run>(a+)+)$",
            ["assertions"] = new JsonArray("run != x"),
        };

        var (branch, _, reason) = await Run(config);

        Assert.Equal("fail", branch);
        Assert.Contains("1000 ms", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_paths_compare_numbers_strings_and_booleans_exactly()
    {
        var input = """{"summary":{"destroy":0,"state":"clean","drift":false},"items":[{"n":3}]}""";

        var (okBranch, okPassed, _) = await Run(Json(input, "$.summary.destroy == 0", "summary.state == clean", "summary.drift == false", "items[0].n >= 3", "summary.state != dirty"));
        var (badBranch, badPassed, badReason) = await Run(Json(input, "summary.destroy == 1", "items[0].n < 3"));

        Assert.Equal(("pass", true), (okBranch, okPassed));
        Assert.Equal(("fail", false), (badBranch, badPassed));
        Assert.Contains("summary.destroy == 1", badReason, StringComparison.Ordinal);
        Assert.Contains("items[0].n < 3", badReason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json at all", "a == 1")]
    [InlineData("""{"a":1}""", "b == 1")]
    [InlineData("""{"a":"x"}""", "a > 1")]
    [InlineData("""{"a":[1]}""", "a[5] == 1")]
    public async Task Json_it_can_not_read_or_a_path_it_can_not_find_fails_closed(string input, string assertion)
    {
        var (branch, passed, _) = await Run(Json(input, assertion));

        Assert.Equal(("fail", false), (branch, passed));
    }

    [Fact]
    public async Task Input_over_a_million_characters_fails_closed()
    {
        var (branch, _, reason) = await Run(Regex(new string('x', 1_000_001), "destroy == 0"));

        Assert.Equal("fail", branch);
        Assert.Contains("at most", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Input_its_source_cut_fails_with_that_reason_instead_of_a_parse_error()
    {
        var (branch, _, reason) = await Run(Json("(cut) {\"a\":1}", "a == 1"));

        Assert.Equal("fail", branch);
        Assert.Contains("was cut", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_malformed_assertion_fails_the_node_instead_of_passing_it()
    {
        var result = await new InvariantGateBlock().Execute(BlockFakes.Context(Json("{}", "destroy 0")), Token);

        Assert.True(result.IsError);
    }

    [Fact]
    public void Config_check_names_a_group_the_pattern_does_not_have_and_a_bad_regex()
    {
        var gate = new InvariantGateBlock();

        var missing = gate.CheckConfig(Regex("x", "destory == 0"));
        var broken = gate.CheckConfig(new JsonObject { ["format"] = "regex", ["input"] = "x", ["pattern"] = "(", ["assertions"] = new JsonArray("a == 1") });
        var fine = gate.CheckConfig(Regex("x", "destroy == 0"));

        Assert.Contains(missing, static p => p.Field == "assertions" && p.Problem.Contains("destory", StringComparison.Ordinal));
        Assert.Contains(broken, static p => p.Field == "pattern");
        Assert.Empty(fine);
    }
}
