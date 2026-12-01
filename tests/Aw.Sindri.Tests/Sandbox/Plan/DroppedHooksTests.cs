using System.Text.Json.Nodes;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>The settings filter that puts a dropped hook out of a sandboxed session (#4650): only the dropped commands go, with the groups and events they leave empty.</summary>
public sealed class DroppedHooksTests
{
    private const string Hooks = "/home/o/.claude/hooks";

    // One matcher group as the installers write it; a fresh node each call, since a node has one parent.
    private static JsonObject Group(string matcher, params string[] commands) => new()
    {
        ["matcher"] = matcher,
        ["hooks"] = new JsonArray([.. commands.Select(c => (JsonNode?)new JsonObject { ["type"] = "command", ["command"] = c })]),
    };

    private static JsonObject KeptGroup() => Group("Bash", $"{Hooks}/block-destructive.sh # aw:block-destructive");

    private static void AssertSameJson(JsonNode expected, string? actual)
    {
        Assert.NotNull(actual);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(actual)), actual);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dropped_command_goes_with_the_group_and_the_event_it_leaves_empty()
    {
        var settings = new JsonObject
        {
            ["model"] = "opus",
            ["permissions"] = new JsonObject { ["allow"] = new JsonArray(JsonValue.Create("Read")) },
            ["hooks"] = new JsonObject
            {
                ["PreToolUse"] = new JsonArray(KeptGroup(), Group(".*", $"{Hooks}/external-write-guard.sh # aw:external-write-guard")),
                ["SubagentStop"] = new JsonArray(Group("Agent", $"{Hooks}/hook-run.sh aw:scope-gate {Hooks}/scope-gate.sh # aw:scope-gate")),
            },
        };

        var filtered = DroppedHooks.WithoutDroppedHooks(settings.ToJsonString());

        var expected = new JsonObject
        {
            ["model"] = "opus",
            ["permissions"] = new JsonObject { ["allow"] = new JsonArray(JsonValue.Create("Read")) },
            ["hooks"] = new JsonObject { ["PreToolUse"] = new JsonArray(KeptGroup()) },
        };
        AssertSameJson(expected, filtered);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_group_keeps_its_other_commands()
    {
        var kept = $"{Hooks}/done-gate-annotate.sh # aw:done-gate-annotate";
        var settings = new JsonObject
        {
            ["hooks"] = new JsonObject { ["PreToolUse"] = new JsonArray(Group("Agent", $"{Hooks}/record-teammate-name.sh # aw:record-teammate-name", kept)) },
        };

        var filtered = DroppedHooks.WithoutDroppedHooks(settings.ToJsonString());

        AssertSameJson(new JsonObject { ["hooks"] = new JsonObject { ["PreToolUse"] = new JsonArray(Group("Agent", kept)) } }, filtered);
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_dropped_inventory_row_is_removed_bare_and_inside_the_cost_wrapper()
    {
        string[] expected = ["external-write-guard", "record-teammate-name", "scope-gate", "send-gate"];
        var dropped = HookInventory.Scripts.Where(s => s.Treatment == HookTreatment.Drop).Select(s => s.Name).ToArray();
        var groups = dropped.SelectMany(n => new JsonNode?[] { Group(".*", $"{Hooks}/{n}.sh # aw:{n}"), Group(".*", $"{Hooks}/hook-run.sh aw:{n} {Hooks}/{n}.sh # aw:{n}") }).ToArray();
        var settings = new JsonObject { ["hooks"] = new JsonObject { ["PreToolUse"] = new JsonArray(groups) }, ["model"] = "opus" };

        var filtered = DroppedHooks.WithoutDroppedHooks(settings.ToJsonString());

        Assert.Equal(expected, dropped);
        AssertSameJson(new JsonObject { ["hooks"] = new JsonObject(), ["model"] = "opus" }, filtered);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"model":"opus"}""")]
    [InlineData("""{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"/h/block-destructive.sh # aw:block-destructive"}]}],"Stop":[]}}""")]
    [InlineData("""{ "hooks": { "PreToolUse": [ { "matcher": "Bash", "hooks": [] }, "text", 7 ], "Stop": "text" } }""")]
    [InlineData("""{"hooks":["/h/send-gate.sh"]}""")]
    [InlineData("""{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":7},{"type":"prompt","prompt":"send-gate.sh"}]}]}}""")]
    [InlineData("""["/h/send-gate.sh"]""")]
    [InlineData("null")]
    public void Settings_with_no_dropped_hook_come_back_as_the_same_text(string settings) =>
        Assert.Same(settings, DroppedHooks.WithoutDroppedHooks(settings));

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"hooks":{"PreToolUse":[""")]
    public void Text_that_is_not_json_gives_no_settings(string settings) =>
        Assert.Null(DroppedHooks.WithoutDroppedHooks(settings));
}
