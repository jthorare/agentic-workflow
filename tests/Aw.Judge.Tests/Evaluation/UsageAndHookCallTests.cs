using Aw.Judge.Core.Evaluation;
using Aw.Judge.Core.Ids;
using Aw.Judge.Core.Providers;
using Aw.Judge.Testing;
using Aw.Kernel.Testing;
using static Aw.Judge.Tests.Evaluation.EvaluatorHarness;

namespace Aw.Judge.Tests.Evaluation;

// Issue 4256: the decision row keeps the deciding CLI's token usage and the hook call the question came from; unknown stays null, never 0.
[Lane(TestLane.Unit)]
public sealed class UsageAndHookCallTests
{
    private static readonly ProviderUsage _usage = new(1200, 34) { Model = "claude-haiku-5-5" };

    [Fact]
    public async Task The_usage_the_cli_reports_is_kept_on_the_decision_row()
    {
        var harness = new EvaluatorHarness();
        var cli = new ScriptedProvider(ProviderName.ClaudeCli).Returns(new ProviderDecided("send", 1, "model") { Usage = _usage });

        _ = await harness.Run(A.Question().Build(), Text("hi"), cli);

        Assert.Equal(_usage, harness.Row.Usage);
    }

    [Fact]
    public async Task A_cli_that_reports_no_usage_leaves_the_row_usage_unknown()
    {
        var harness = new EvaluatorHarness();

        _ = await harness.Run(A.Question().Build(), Text("hi"), new ScriptedProvider(ProviderName.ClaudeCli).Decides("send", 1));

        Assert.Null(harness.Row.Usage);
    }

    [Fact]
    public async Task An_escalation_keeps_no_usage()
    {
        var harness = new EvaluatorHarness();
        var below = new ScriptedProvider(ProviderName.ClaudeCli).Returns(new ProviderDecided("send", 0.1, "model") { Usage = _usage });

        _ = await harness.Run(A.Question().WithThreshold(0.8).Build(), Text("hi"), below);

        Assert.Null(harness.Row.Decision);
        Assert.Null(harness.Row.Usage);
    }

    [Fact]
    public async Task The_hook_call_is_stored_on_the_decision_row()
    {
        var harness = new EvaluatorHarness();
        var call = HookCall.From("s-1:4242:1795510634.123456");
        var context = new EvaluationContext { Providers = [new ScriptedProvider(ProviderName.ClaudeCli).Decides("send", 1)], HookCall = call };

        _ = await harness.Run(A.Question().Build(), Text("hi"), context);

        Assert.Equal(call, harness.Row.HookCall);
    }

    [Fact]
    public async Task Without_a_hook_call_the_row_has_none()
    {
        var harness = new EvaluatorHarness();

        _ = await harness.Run(A.Question().Build(), Text("hi"), new ScriptedProvider(ProviderName.ClaudeCli).Decides("send", 1));

        Assert.Null(harness.Row.HookCall);
    }
}
