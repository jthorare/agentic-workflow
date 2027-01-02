using Aw.Sindri.Client.Adapters;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Library;

namespace Aw.Sindri.Tests.Boards;

public sealed class VerifyAndFormatTemplateTests
{
    [Fact, Trait("Lane", "unit")]
    public void Verification_pins_the_checkout_script_and_metrics_without_any_model_steps()
    {
        var spec = Load();
        Assert.Equal("one-per-workflow", spec["concurrency"]!.GetValue<string>());
        Assert.False(spec.ContainsKey("budget"));
        var nodes = Nodes(spec);
        var types = nodes.Values.Select(static node => node["type"]!.GetValue<string>()).ToArray();
        Assert.DoesNotContain("run_agent", types, StringComparer.Ordinal);
        Assert.DoesNotContain("run_skill", types, StringComparer.Ordinal);
        Assert.DoesNotContain("prompt", types, StringComparer.Ordinal);
        Assert.Equal("manual", nodes["start"]["type"]!.GetValue<string>());
        Assert.Equal("command_gate", nodes["verify"]["type"]!.GetValue<string>());
        var verify = nodes["verify"]["config"]!;
        Assert.Equal("REPO_PATH", verify["cwd"]!.GetValue<string>());
        Assert.Equal("low", verify["risk"]!.GetValue<string>());
        Assert.Equal("25m", verify["timeout"]!.GetValue<string>());
        Assert.Equal(
            ["bash", "TOOLKIT_DIR/scripts/verify-changed.sh", "--base", "{{base_ref.result}}", "--json", "--report-only", "--roi-log", "ROI_LOG_PATH"],
            verify["command"]!.AsArray().Select(static arg => arg!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("{}", "origin/main")]
    [InlineData("""{"baseRef":"origin/release"}""", "origin/release")]
    public void The_manual_payload_can_override_the_default_base(string payload, string expected)
    {
        var config = Nodes(Load())["base_ref"]["config"]!;
        Assert.Equal("{{trigger.payload}}", config["input"]!.GetValue<string>());
        var run = InProcessCodePort.Execute(config["code"]!.GetValue<string>(), payload, TestContext.Current.CancellationToken);
        Assert.True(run.IsSuccess, run.IsError ? run.Error.ToString() : string.Empty);
        Assert.Equal(expected, JsonNode.Parse(run.Value)!.GetValue<string>());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"passed":true,"failed":0,"checks":[]}""", "pass")]
    [InlineData("""{"passed":false,"failed":1,"checks":[{"id":"prose"}]}""", "fail")]
    public async Task The_gate_reads_the_boolean_from_the_report(string report, string expected)
    {
        var nodes = Nodes(Load());
        Assert.Equal("invariant_gate", nodes["gate"]["type"]!.GetValue<string>());
        var gate = nodes["gate"]["config"]!.AsObject();
        Assert.Equal("json", gate["format"]!.GetValue<string>());
        Assert.Equal("{{verify.stdout}}", gate["input"]!.GetValue<string>());
        Assert.Equal("passed == true", Assert.Single(gate["assertions"]!.AsArray())!.GetValue<string>());
        gate["input"] = report;
        var result = await new InvariantGateBlock().Execute(BlockFakes.Context(gate), TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(expected, Assert.Single(result.Value.Taken));
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_a_failed_check_wakes_the_card_for_the_requested_pull_request_and_commit()
    {
        var spec = Load();
        var nodes = Nodes(spec);
        var wake = Assert.Single(nodes.Values, static n => string.Equals(n["type"]!.GetValue<string>(), "board_card_wake", StringComparison.Ordinal));
        Assert.Equal("wake", wake["id"]!.GetValue<string>());
        Assert.Equal("checks", wake["config"]!["event"]!.GetValue<string>());
        Assert.Equal("{{trigger.payload.pr}}", wake["config"]!["pr"]!.GetValue<string>());
        Assert.Equal("{{trigger.payload.headSha}}", wake["config"]!["headSha"]!.GetValue<string>());
        Assert.Contains("{{gate.reason}}", nodes["notify_checks_failed"]["config"]!["body"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("{{verify.stdout}}", nodes["notify_checks_failed"]["config"]!["body"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("{{verify.reason}}", nodes["notify_tool_failed"]["config"]!["body"]!.GetValue<string>(), StringComparison.Ordinal);

        var edges = spec["edges"]!.AsArray().Select(static e =>
            (e!["from"]!.GetValue<string>(), e["output"]?.GetValue<string>(), e["to"]!.GetValue<string>()));
        (string From, string? Output, string To)[] expected =
        [
            ("start", null, "base_ref"),
            ("base_ref", null, "verify"),
            ("verify", "succeeded", "gate"),
            ("verify", "failed", "notify_tool_failed"),
            ("verify", "refused", "notify_tool_failed"),
            ("gate", "pass", "notify_passed"),
            ("gate", "fail", "notify_checks_failed"),
            ("gate", "fail", "wake"),
        ];
        Assert.Equivalent(expected, edges.ToArray(), strict: true);
    }

    private static Dictionary<string, JsonObject> Nodes(JsonObject spec) =>
        spec["nodes"]!.AsArray().Select(static node => node!.AsObject()).ToDictionary(static node => node["id"]!.GetValue<string>(), StringComparer.Ordinal);

    private static JsonObject Load()
    {
        var path = Path.Combine(LibraryValidateTests.RepoRoot(), "templates", "workflows", "stock", "verify-and-format-v1.yaml");
        var json = new YamlToJsonConverter().Convert(File.ReadAllText(path));
        Assert.True(json.IsSuccess, json.IsError ? json.Error.ToString() : string.Empty);
        return JsonNode.Parse(json.Value)!.AsObject();
    }
}
