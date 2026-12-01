using System.Text.Json.Nodes;
using System.Xml.Linq;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Theme;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#4690: a run whose tokens are at or over its budget, and that Sindri does not serve as ended on it ('tokens.overBudget' false: its called run failed, say), shows its tokens line in the attention colour with "at its budget" in the words. Every other run keeps its line.</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailAtBudgetTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1200, "1,200 / 1,000 tokens, at its budget")]
    [InlineData(1000, "1,000 / 1,000 tokens, at its budget")]
    public async Task A_run_at_its_budget_that_did_not_end_on_it_says_so_in_the_attention_colour(int used, string words)
    {
        _f.ServeRun(Failed(used, budget: 1000, overBudget: false));

        var run = await _f.OpenedRun(Token);

        Assert.Equal((true, words, false), (run.TokensAtBudget, run.TokensText, run.TokensOver));
    }

    [Theory]
    [InlineData(999, "999 / 1,000 tokens")]
    [InlineData(12, "12 / 1,000 tokens")]
    public async Task A_run_under_its_budget_keeps_the_quiet_line(int used, string words)
    {
        _f.ServeRun(Failed(used, budget: 1000, overBudget: false));

        var run = await _f.OpenedRun(Token);

        Assert.Equal((false, words, false), (run.TokensAtBudget, run.TokensText, run.TokensOver));
    }

    [Fact]
    public async Task A_run_with_no_kept_budget_keeps_the_quiet_line()
    {
        _f.ServeRun(Failed(used: 1200, budget: null, overBudget: false));

        var run = await _f.OpenedRun(Token);

        Assert.Equal((false, "1,200 tokens", false), (run.TokensAtBudget, run.TokensText, run.TokensOver));
    }

    [Fact]
    public async Task A_run_that_ended_on_its_budget_keeps_the_failed_colour_and_its_words()
    {
        _f.ServeRun(Failed(used: 1200, budget: 1000, overBudget: true));

        var run = await _f.OpenedRun(Token);

        Assert.Equal((false, "1,200 / 1,000 tokens", true), (run.TokensAtBudget, run.TokensText, run.TokensOver));
    }

    [Fact]
    public void The_tokens_line_takes_the_attention_colour_from_the_at_budget_class()
    {
        var page = XDocument.Load(Path.Combine(UiSource.Library, "Views", "Workflows", "WorkflowsPage.axaml"));
        var line = page.Descendants().Single(e => string.Equals(e.Attribute("Text")?.Value, "{Binding Run.TokensText}", StringComparison.Ordinal));
        var colour = page.Descendants()
            .Where(e => string.Equals(e.Attribute("Selector")?.Value, "TextBlock.at-budget", StringComparison.Ordinal))
            .SelectMany(style => style.Elements())
            .Where(e => string.Equals(e.Attribute("Property")?.Value, "Foreground", StringComparison.Ordinal))
            .Select(e => e.Attribute("Value")?.Value)
            .FirstOrDefault();

        Assert.Equal("{Binding Run.TokensAtBudget}", line.Attribute("Classes.at-budget")?.Value);
        Assert.Equal("{DynamicResource Brush.Attention}", colour);
    }

    // A failed parent whose called run failed: the error is not the run's own budget refusal.
    private static JsonNode Failed(int used, int? budget, bool overBudget)
    {
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = used, ["budget"] = budget, ["overBudget"] = overBudget };
        served["error"] = "node 'sub' failed: SND-GRAPH-102: the called run nightly@1-1 failed: node 'ask' failed: SND-GRAPH-135: the run has used 600 of its 500-token budget, so 'ask' did not start";
        return served;
    }
}
