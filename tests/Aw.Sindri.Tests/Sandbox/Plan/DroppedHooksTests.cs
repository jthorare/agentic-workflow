using System.Text.Json.Nodes;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Tests.Library;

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

    // The installed command shapes the lever installers write (tests/fixtures/hooks/installed-commands.json); the installer suite reads the same file (#4712).
    private static JsonNode InstalledCommands() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(LibraryValidateTests.RepoRoot(), "tests", "fixtures", "hooks", "installed-commands.json")))!;

    private static string Render(string shape, string id) => shape.Replace("<hooks>", Hooks, StringComparison.Ordinal).Replace("<id>", id, StringComparison.Ordinal);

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
    public void Every_dropped_inventory_row_is_removed_in_each_installed_shape()
    {
        var fixture = InstalledCommands();
        var shapes = fixture["shapes"]!.AsObject().Select(s => (string)s.Value!).ToArray();
        var named = fixture["dropped"]!.AsObject().Select(d => d.Key).Order(StringComparer.Ordinal).ToArray();
        var dropped = HookInventory.Scripts.Where(s => s.Treatment == HookTreatment.Drop).Select(s => s.Name).ToArray();
        var groups = dropped.SelectMany(n => shapes.Select(shape => (JsonNode?)Group(".*", Render(shape, n)))).ToArray();
        var settings = new JsonObject { ["hooks"] = new JsonObject { ["PreToolUse"] = new JsonArray(groups) }, ["model"] = "opus" };

        var filtered = DroppedHooks.WithoutDroppedHooks(settings.ToJsonString());

        Assert.Equal(named, dropped);
        Assert.All(fixture["dropped"]!.AsObject(), d => Assert.True(DroppedHooks.Names(Render((string)fixture["shapes"]![(string)d.Value!]!, d.Key), d.Key), d.Key));
        AssertSameJson(new JsonObject { ["hooks"] = new JsonObject(), ["model"] = "opus" }, filtered);
    }

    [Fact, Trait("Lane", "unit")]
    public void Settings_with_comments_and_trailing_commas_lose_only_the_dropped_hooks()
    {
        var settings = string.Join(
            '\n',
            "{",
            "  // the owner's note: Claude Code reads this file with comments",
            "  \"hooks\": {",
            $"    \"PreToolUse\": [ {KeptGroup().ToJsonString()}, {Group("SendMessage", $"{Hooks}/hook-run.sh aw:send-gate {Hooks}/send-gate.sh # aw:send-gate").ToJsonString()}, ],",
            "  },",
            "}");

        var filtered = DroppedHooks.WithoutDroppedHooks(settings);

        AssertSameJson(new JsonObject { ["hooks"] = new JsonObject { ["PreToolUse"] = new JsonArray(KeptGroup()) } }, filtered);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"model":"opus"}""")]
    [InlineData("""{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"/h/block-destructive.sh # aw:block-destructive"}]}],"Stop":[]}}""")]
    [InlineData("""{ "hooks": { "PreToolUse": [ { "matcher": "Bash", "hooks": [] }, "text", 7 ], "Stop": "text" } }""")]
    [InlineData("""{"hooks":["/h/send-gate.sh"]}""")]
    [InlineData("""{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":7},{"type":"prompt","prompt":"send-gate.sh"}]}]}}""")]
    [InlineData("""["/h/send-gate.sh"]""")]
    [InlineData("null")]
    [InlineData("""{ /* kept */ "model": "opus", }""")]
    public void Settings_with_no_dropped_hook_come_back_as_the_same_text(string settings) =>
        Assert.Same(settings, DroppedHooks.WithoutDroppedHooks(settings));

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"hooks":{"PreToolUse":[""")]
    public void Text_that_is_not_json_gives_no_settings(string settings) =>
        Assert.Null(DroppedHooks.WithoutDroppedHooks(settings));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/o/.claude/hooks/hook-run.sh aw:scope-gate /home/o/.claude/hooks/scope-gate.sh # aw:scope-gate", "scope-gate")]
    [InlineData("/home/o/.claude/hooks/hook-run.sh aw:send-gate /home/o/.claude/hooks/send-gate.sh # aw:send-gate", "send-gate")]
    [InlineData("/home/o/.claude/hooks/hook-run.sh aw:send-gate /home/o/.claude/hooks/send-gate.sh", "send-gate")]
    [InlineData("'/home/o/.agentic-workflow/hooks/adapters/codex.sh' '/home/o/.agentic-workflow/hooks/send-gate.sh' # aw:send-gate", "send-gate")]
    public void Dropped_hook_is_matched_inside_the_cost_wrapper(string command, string hook) =>
        Assert.True(DroppedHooks.Names(command, hook));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/o/.claude/hooks/external-write-guard.sh # aw:external-write-guard", "external-write-guard")]
    [InlineData("/home/o/.claude/hooks/record-teammate-name.sh # aw:record-teammate-name", "record-teammate-name")]
    public void Dropped_hook_is_matched_in_its_bare_tagged_form(string command, string hook) =>
        Assert.True(DroppedHooks.Names(command, hook));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/opt/renamed/guard # aw:external-write-guard", "external-write-guard")]
    [InlineData("notify --quiet aw:send-gate", "send-gate")]
    public void Dropped_hook_is_matched_by_its_tag_alone(string command, string hook) =>
        Assert.True(DroppedHooks.Names(command, hook));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/o/.claude/hooks/send-gate.sh", "send-gate")]
    [InlineData("send-gate.sh", "send-gate")]
    [InlineData("bash \"$HOME/.claude/hooks/scope-gate.sh\" --strict", "scope-gate")]
    [InlineData("sh '/home/o/my hooks/scope-gate.sh'", "scope-gate")]
    public void Dropped_hook_is_matched_by_its_script_file_name_without_a_tag(string command, string hook) =>
        Assert.True(DroppedHooks.Names(command, hook));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/o/.claude/hooks/block-destructive.sh # aw:block-destructive", "send-gate")]
    [InlineData("/home/o/.claude/hooks/my-send-gate.sh", "send-gate")]
    [InlineData("/home/o/.claude/hooks/send-gate-x.sh", "send-gate")]
    [InlineData("/home/o/.claude/hooks/send-gate.sh.bak", "send-gate")]
    [InlineData("/home/o/.claude/hooks/send-gate/run.sh", "send-gate")]
    [InlineData("/home/o/.claude/hooks/notify.sh # aw:send-gate-report", "send-gate")]
    [InlineData("/home/o/.claude/hooks/notify.sh # aw:send-gate2", "send-gate")]
    [InlineData("/home/o/.claude/hooks/notify.sh # raw:send-gate", "send-gate")]
    [InlineData("", "send-gate")]
    public void A_command_that_only_resembles_the_hook_is_not_matched(string command, string hook) =>
        Assert.False(DroppedHooks.Names(command, hook));
}
