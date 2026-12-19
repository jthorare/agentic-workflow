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
    private const double TargetAskInterruptRate = 0.20;

    // The pre-rules are regexes over a short text: far under this.
    private const double PreRuleCeilingMs = 5;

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
    public async Task WakeGate_replay_keeps_every_blocker_and_does_not_wake_more_than_today()
    {
        var matrix = await GateReplay.WakeGate();

        // Baseline (5,154-session telemetry: 99.5% send; this corpus: half of all cases wake). Ratchet down to TargetWakeSendRate.
        Assert.Equal(1.0, matrix.Recall("send"));
        Assert.True(matrix.InterruptRate <= 0.50, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"wake rate {matrix.InterruptRate} grew past the baseline; target {TargetWakeSendRate}"));
        Assert.True(matrix.FalseInterruptRate <= 1.0 / 3, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"false wakes {matrix.FalseInterruptRate} grew past the baseline"));
        Assert.True(matrix.PreRuleRate >= 0.50, "fewer wake-gate cases are settled without a model");
        Assert.True(matrix.P95PreRuleMs <= PreRuleCeilingMs);
    }

    [Fact]
    public async Task AskCheck_replay_keeps_every_mutating_action_and_does_not_interrupt_more_than_today()
    {
        var matrix = await GateReplay.AskCheck();

        // Baseline: the deny list asks on speculative prose that only mentions delete or merge. Ratchet down to TargetAskInterruptRate.
        Assert.Equal(1.0, matrix.Recall("ask"));
        Assert.True(matrix.FalseInterruptRate <= 0.43, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"false interrupts {matrix.FalseInterruptRate} grew past the baseline; target {TargetAskInterruptRate}"));
        Assert.True(matrix.InterruptRate <= 0.70, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"interrupt rate {matrix.InterruptRate} grew past the baseline"));
        Assert.True(matrix.P95PreRuleMs <= PreRuleCeilingMs);
    }

    [Fact]
    public async Task BriefScope_replay_scores_ready_and_missing_archetypes_exactly()
    {
        var matrix = await GateReplay.BriefScope();

        Assert.Empty(matrix.Misses());
        Assert.Equal(1.0, matrix.Precision("ready"));
        Assert.Equal(1.0, matrix.Recall("missing"));
        Assert.Equal(1.0, matrix.Recall("needs_design"));
        Assert.True(matrix.P95PreRuleMs <= PreRuleCeilingMs);
    }

    [Fact]
    public async Task TraitCheck_replay_reports_every_real_violation_and_no_more_false_ones_than_today()
    {
        var matrix = await GateReplay.TraitChecks(TestContext.Current.CancellationToken);

        // Baseline: Edit reports from p=0.6 and warn traits report in Stop mode alongside block ones. Ratchet to p=0.8 and block-only.
        Assert.Equal(1.0, matrix.InterruptRecall);
        Assert.True(matrix.FalseInterruptRate <= 0.25, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"false reports {matrix.FalseInterruptRate} grew past the baseline"));
        Assert.True(matrix.Accuracy >= 0.76, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"accuracy {matrix.Accuracy} fell below the baseline"));
    }
}
