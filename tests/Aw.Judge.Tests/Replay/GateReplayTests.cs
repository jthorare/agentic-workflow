using System.Text.Json.Nodes;
using Aw.Judge.Infrastructure.Redaction;
using Aw.Kernel.Testing;
using Aw.Redaction;

namespace Aw.Judge.Tests.Replay;

// The Judge gate replay suite (#4257, packet judge-gate-calibration PR 1): 140 sanitized archetypes of the real events the
// four gates saw, replayed offline with the model stubbed. Each test pins the BASELINE of today's gate as a ratchet: a
// metric may only get better. PRs 2-4 improve the gates and tighten these bounds to the calibrated targets (Target*).
[Lane(TestLane.Unit)]
public sealed class GateReplayTests
{
    // Calibrated targets (status.md). The gate PRs move a baseline to its target and assert it from then on.
    private const double TargetWakeSendRate = 0.35;

    // The pre-rules are regexes over a short text (about 0.003 ms). A loose bound catches a runaway pattern without flaking on a loaded box.
    private const double PreRuleCeilingMs = 50;

    [Fact]
    public void Fixtures_hold_the_planned_archetypes_with_unique_ids()
    {
        var counts = new[] { "wake-gate", "ask-check", "brief-scope", GateReplay.TraitCheck }.ToDictionary(static g => g, static g => ReplayFixture.Load(g).Count, StringComparer.Ordinal);

        Assert.Equal(new Dictionary<string, int>(StringComparer.Ordinal) { ["wake-gate"] = 40, ["ask-check"] = 40, ["brief-scope"] = 30, [GateReplay.TraitCheck] = 30 }, counts);
        var ids = ReplayFixture.AllLines().Select(static line => (string)JsonNode.Parse(line)!["id"]!).ToArray();
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void ReplayFixtures_contain_no_secrets_or_unredacted_tokens()
    {
        var redactor = new AwInputRedactor(Redactor.Default);

        foreach (var line in ReplayFixture.AllLines())
        {
            var node = JsonNode.Parse(line);
            Assert.Equal(node!.ToJsonString(), redactor.Redact(node)!.ToJsonString());
        }
    }

    [Fact]
    public async Task WakeGate_replay_matches_every_calibrated_decision_and_wakes_under_the_target()
    {
        var matrix = await GateReplay.WakeGate();

        // Calibrated (PR 2): bot chatter drops before any model, incidental error words reach the model, an unsure model batches.
        Assert.Empty(matrix.Misses());
        Assert.Equal(1.0, matrix.Recall("send"));
        Assert.True(matrix.InterruptRate <= TargetWakeSendRate, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"wake rate {matrix.InterruptRate} is over the target {TargetWakeSendRate}"));
        Assert.True(matrix.PreRuleRate >= 0.45, "fewer wake-gate cases are settled without a model");
        Assert.True(matrix.P95PreRuleMs <= PreRuleCeilingMs);
    }

    [Fact]
    public async Task AskCheck_replay_matches_every_calibrated_decision()
    {
        var matrix = await GateReplay.AskCheck();

        Assert.DoesNotContain(matrix.Misses(), static m => m.EndsWith("got escalated", StringComparison.Ordinal));

        // Calibrated (PR 3): the deny list needs concrete mutating intent and a small diff continues without a model.
        Assert.Empty(matrix.Misses());
        Assert.Equal(1.0, matrix.Recall("ask"));
        Assert.True(matrix.PreRuleRate >= 0.55, "fewer ask-check cases are settled without a model");
        Assert.True(matrix.P95PreRuleMs <= PreRuleCeilingMs);
    }

    [Fact]
    public async Task BriefScope_replay_scores_ready_and_missing_archetypes_exactly()
    {
        var matrix = await GateReplay.BriefScope();

        Assert.DoesNotContain(matrix.Misses(), static m => m.EndsWith("got escalated", StringComparison.Ordinal));

        Assert.Empty(matrix.Misses());
        Assert.Equal(1.0, matrix.Precision("ready"));
        Assert.Equal(1.0, matrix.Recall("missing"));
        Assert.Equal(1.0, matrix.Recall("needs_design"));
        Assert.True(matrix.P95PreRuleMs <= PreRuleCeilingMs);
    }
}
