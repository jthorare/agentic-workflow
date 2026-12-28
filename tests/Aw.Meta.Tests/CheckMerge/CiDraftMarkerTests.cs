using Aw.Meta.Core.Gate;
using Aw.Meta.Core.Github;

namespace Aw.Meta.Tests.CheckMerge;

/// <summary>A draft run's result check never reads as a pass, and stops counting once the full run reports (issue 5936).</summary>
public sealed class CiDraftMarkerTests
{
    private static readonly RequiredCheck _lint = new("Merge gate checks", "SUCCESS", "pass");
    private static readonly RequiredCheck _draft = new("CI result (skipped: draft)", "SUCCESS", "pass");
    private static readonly RequiredCheck _cancelled = new("CI result (skipped: draft)", "CANCELLED", "cancel");
    private static readonly RequiredCheck _full = new("CI result", "SUCCESS", "pass");

    private static string[] Failed(params RequiredCheck[] checks) => [.. CiGate.CheckSteps(checks, all: true).Where(step => step.Verdict != GateVerdict.Pass).Select(step => step.Name)];

    [Fact, Trait("Lane", "unit")]
    public void A_draft_run_is_no_pass_for_the_ci_gate() => Assert.Equal(["CI result (skipped: draft)"], Failed(_lint, _draft), StringComparer.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void A_full_run_on_the_same_head_supersedes_the_draft_one()
    {
        Assert.Empty(Failed(_lint, _draft, _full));
        Assert.Empty(Failed(_lint, _cancelled, _full));
        Assert.Null(CiStanding.NoVerdict([_lint, _draft, _full], new HashSet<long>()));
        Assert.Null(CiStanding.NoVerdict([_lint, _cancelled, _full], new HashSet<long>()));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_cancelled_draft_result_is_not_a_red_check() =>
        Assert.NotNull(CiStanding.NoVerdict([_lint, _cancelled], new HashSet<long>()));
}
