using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The verdict rule of issue 7049: "fixed" needs three fails on the old commit and three passes on the new one, and nothing else is "fixed".</summary>
[Lane(TestLane.Unit)]
public sealed class ProofRulesTests
{
    [Theory]
    [InlineData("FFF", "PPP", ProofVerdict.Fixed)]
    [InlineData("FFF", "FFF", ProofVerdict.StillThere)]
    [InlineData("PPP", "PPP", ProofVerdict.NeverFailed)]
    [InlineData("PPP", "FFF", ProofVerdict.NeverFailed)]
    [InlineData("FFF", "PPF", ProofVerdict.ComesAndGoes)]
    [InlineData("FFF", "FFP", ProofVerdict.ComesAndGoes)]
    [InlineData("FFP", "PPP", ProofVerdict.ComesAndGoes)]
    [InlineData("PPF", "PPP", ProofVerdict.ComesAndGoes)]
    [InlineData("FF?", "PPP", ProofVerdict.CantTell)]
    [InlineData("FFF", "PP?", ProofVerdict.CantTell)]
    [InlineData("FP?", "PPP", ProofVerdict.CantTell)]
    [InlineData("FF", "PPP", ProofVerdict.CantTell)]
    [InlineData("FFF", "PP", ProofVerdict.CantTell)]
    [InlineData("FFF", "PPPP", ProofVerdict.CantTell)]
    [InlineData("", "", ProofVerdict.CantTell)]
    public void The_verdict_of_the_runs(string old, string @new, ProofVerdict verdict) =>
        Assert.Equal(verdict, ProofRules.Decide([.. Runs(ProofSide.Old, old), .. Runs(ProofSide.New, @new)]).Verdict);

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void The_three_runs_have_to_be_numbered_one_through_three(int number)
    {
        ProofRun[] runs = [.. Runs(ProofSide.Old, "FFF"), .. Runs(ProofSide.New, "PPP")];
        runs[0] = runs[0] with { Number = number };
        Assert.Equal(ProofVerdict.CantTell, ProofRules.Decide(runs).Verdict);
    }

    [Fact]
    public void Prose_cannot_turn_an_unknown_run_into_a_pass()
    {
        ProofRun[] runs = [.. Runs(ProofSide.Old, "FFF"), .. Runs(ProofSide.New, "PP?")];
        runs[^1] = runs[^1] with { Reason = "Fixed. All checks passed." };
        Assert.Equal(ProofVerdict.CantTell, ProofRules.Decide(runs).Verdict);
    }

    [Fact]
    public void A_verdict_that_cant_tell_names_the_run_and_its_reason()
    {
        var finding = ProofRules.Decide([new(ProofSide.Old, 1, ProofAnswer.Unknown, "the page didn't answer")]);

        Assert.Equal(ProofVerdict.CantTell, finding.Verdict);
        Assert.Contains("old commit", finding.Reason, StringComparison.Ordinal);
        Assert.Contains("the page didn't answer", finding.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("goto:passed click:passed", ProofAnswer.Passed)]
    [InlineData("goto:passed click:failed", ProofAnswer.Failed)]
    [InlineData("goto:passed click:failed click:broken", ProofAnswer.Failed)]
    [InlineData("goto:passed click:broken", ProofAnswer.Unknown)]
    [InlineData("goto:passed click:broken click:failed", ProofAnswer.Unknown)]
    [InlineData("goto:failed click:failed", ProofAnswer.Unknown)]
    [InlineData("goto:passed click:odd", ProofAnswer.Unknown)]
    [InlineData("", ProofAnswer.Unknown)]
    public void What_a_run_says_is_what_its_first_step_without_a_pass_says(string steps, ProofAnswer answer) =>
        Assert.Equal(answer, ProofRules.Read(Steps("desktop", steps)).Answer);

    [Fact]
    public void One_window_size_that_says_nothing_makes_the_whole_run_say_nothing()
    {
        var (answer, reason) = ProofRules.Read([.. Steps("desktop", "goto:passed click:failed"), .. Steps("phone", "goto:passed click:broken")]);

        Assert.Equal(ProofAnswer.Unknown, answer);
        Assert.Contains("phone", reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"steps":[{"action":"goto"},{"action":"click"}]}""", null)]
    [InlineData("""{"login":null,"steps":[{"action":"goto"},{"action":"click"}]}""", null)]
    [InlineData("""{"steps":[{"action":"click"},{"action":"goto"}]}""", "goto")]
    [InlineData("""{"steps":[{"action":"goto"}]}""", "after")]
    [InlineData("""{"steps":[]}""", "goto")]
    [InlineData("""{"login":{"emailEnv":"A"},"steps":[{"action":"goto"},{"action":"click"}]}""", "sign in")]
    [InlineData("""{"login":{},"login":null,"steps":[{"action":"goto"},{"action":"click"}]}""", "twice")]
    [InlineData("[]", "JSON object")]
    [InlineData("nope", "JSON object")]
    [InlineData("", "JSON object")]
    [InlineData(null, "JSON object")]
    public void What_a_check_may_hold(string? script, string? problem)
    {
        var found = ProofScript.Problem(script);

        if (problem is null)
        {
            Assert.Null(found);
        }
        else
        {
            Assert.Contains(problem, found, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_check_has_a_longest_length() => Assert.NotNull(ProofScript.Problem(new string(' ', ProofScript.MaxLength + 1)));

    private static IEnumerable<ProofRun> Runs(ProofSide side, string answers) => answers.Select((a, i) =>
        new ProofRun(side, i + 1, a == 'P' ? ProofAnswer.Passed : a == 'F' ? ProofAnswer.Failed : ProofAnswer.Unknown, a == 'P' ? null : "why"));

    [Theory]
    [InlineData("goto:passed click:failed")]
    [InlineData("goto:passed click:passed")]
    public void A_page_that_cannot_be_judged_is_no_fail_and_no_pass(string steps)
    {
        var made = Steps("desktop", steps);
        made[1] = made[1] with { PageProblem = "the page answered 500" };

        var (answer, reason) = ProofRules.Read(made);

        Assert.Equal((ProofAnswer.Unknown, "step 2 (click, desktop): the page answered 500"), (answer, reason));
    }

    private static ProofStep[] Steps(string viewport, string steps) =>
        [.. steps.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((s, i) => new ProofStep(viewport, i + 1, s.Split(':')[0], s.Split(':')[1]))];
}
