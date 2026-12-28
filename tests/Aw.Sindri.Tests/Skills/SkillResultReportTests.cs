using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.Skills;

/// <summary>SND-CARD-OUTCOME: the versioned 'report' of a result file, for the ends that have no pull request. All cases are synthetic.</summary>
[Lane(TestLane.Unit)]
public sealed class SkillResultReportTests
{
    private const string Resolution = "/home/u/.agentic-workflow/bugfix/acme-api/eng-1/resolution.md";

    private static readonly DateTimeOffset _started = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static SkillResultInput Input(string json, int? version = 1, DateTimeOffset? modified = null) =>
        new(new SkillResultFile(Encoding.UTF8.GetBytes(json), modified ?? _started.AddMinutes(30)), "bugFixOrchestrator", SkillFixtures.BugFixOrchestrator, _started, LastHandledTurnEnd: null, static _ => true)
        {
            ReportVersion = version,
        };

    private static string Result(string report, string extra = "") =>
        $$"""{"skill":"bugFixOrchestrator","status":"unresolved","artifacts":["{{Resolution}}"],"summary":"s"{{extra}},"report":{{report}}}""";

    private const string Done = """{"kind":"done","summary":"Working as designed. Follow-up moved to OPS-1."}""";

    [Fact]
    public void A_done_report_completes_the_step_without_a_pull_request()   // FRN-9006
    {
        var decision = SkillResultReader.Decide(Input(Result(Done)));

        Assert.Equal((SkillResultKind.Complete, SkillReport.NoCodeOutcome), (decision.Kind, decision.Outcome));
        Assert.Equal("Working as designed. Follow-up moved to OPS-1.", decision.Report?.Summary);
    }

    [Fact]
    public void An_old_graph_ignores_the_report_and_reads_the_result_as_before()
    {
        var decision = SkillResultReader.Decide(Input(Result(Done), version: null));

        Assert.Equal((SkillResultKind.Complete, "unresolved"), (decision.Kind, decision.Outcome));
        Assert.Null(decision.Report);
    }

    [Theory]
    [InlineData("""{"kind":"waiting","summary":"Fix is ready.","question":"May I publish?"}""", "May I publish?")]   // GH-5696-PH2
    [InlineData("""{"kind":"blocked","summary":"No UI stack.","nextAction":"Start the stack."}""", "Blocked: No UI stack. Next: Start the stack.")]   // FRN-9014
    [InlineData("""{"kind":"ready_local","summary":"Local tests pass.","branch":"wf/x/work","commit":"9e4a184bfe0c2d1f6a3b7c5d8e9f001122334455"}""", "Ready locally, not published: Local tests pass. (branch wf/x/work at 9e4a184bfe0c2d1f6a3b7c5d8e9f001122334455)")]   // FRN-8992
    public void An_unfinished_report_waits_for_the_owner_with_its_reason(string report, string question)
    {
        var decision = SkillResultReader.Decide(Input(Result(report)));

        Assert.Equal((SkillResultKind.OwnerWaiting, SkillWaitReason.Question), (decision.Kind, decision.Reason));
        Assert.Equal(question, decision.Text);
        Assert.NotNull(decision.Report);
    }

    [Theory]
    [InlineData("""{"kind":"shipped","summary":"x"}""", "")]
    [InlineData("""{"kind":"done","summary":" "}""", "")]
    [InlineData("""{"kind":"blocked","summary":"x"}""", "")]
    [InlineData("""{"kind":"waiting","summary":"x"}""", "")]
    [InlineData("""{"kind":"ready_local","summary":"x","branch":"b","commit":"abc"}""", "")]
    [InlineData(Done, ",\"pr\":\"acme/api#4\"")]
    [InlineData(Done, ",\"prs\":[\"acme/api#4\"]")]
    [InlineData(Done, ",\"branch\":\"wf/x/work\"")]
    [InlineData("""{"kind":"done","summary":"x","remainingWork":["publish"]}""", "")]
    [InlineData("\"done\"", "")]
    public void A_bad_or_contradicting_report_never_completes_the_step(string report, string extra)
    {
        var decision = SkillResultReader.Decide(Input(Result(report, extra)));

        Assert.Equal((SkillResultKind.OwnerWaiting, SkillWaitReason.Unreadable), (decision.Kind, decision.Reason));
        Assert.StartsWith("report", decision.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void An_oversized_report_field_is_refused_and_not_cut()
    {
        var decision = SkillResultReader.Decide(Input(Result($$"""{"kind":"done","summary":"{{new string('é', 513)}}"}""")));

        Assert.Equal(SkillWaitReason.Unreadable, decision.Reason);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\"  \"")]
    public void A_blank_pull_request_is_no_pull_request(string pr)
    {
        var decision = SkillResultReader.Decide(Input($$"""{"skill":"bugFixOrchestrator","status":"resolved","branch":"b","pr":{{pr}},"artifacts":["{{Resolution}}"]}"""));

        Assert.Equal(SkillResultKind.StepFailed, decision.Kind);
    }

    [Fact]
    public void A_report_from_before_the_launch_or_before_the_last_prompt_completes_nothing()
    {
        var stale = SkillResultReader.Decide(Input(Result(Done), modified: _started.AddMinutes(-1)));
        var prompted = SkillResultReader.Decide(Input(Result(Done)) with { LastPrompt = _started.AddHours(1) });
        var handled = SkillResultReader.Decide(Input(Result(Done)) with { LastHandledTurnEnd = _started.AddHours(1) });

        Assert.Equal(SkillWaitReason.NoResult, stale.Reason);
        Assert.Equal(SkillResultKind.Working, prompted.Kind);
        Assert.Equal(SkillResultKind.StillWaiting, handled.Kind);
    }
}
