using Aw.Readiness.Core;
using Aw.Readiness.Core.Criteria;
using Aw.Readiness.Core.Ports;
using Aw.Readiness.Core.Scoring;
using Aw.Readiness.Testing;

namespace Aw.Readiness.Tests.Criteria;

public sealed class SecurityAndTaskChecksTests
{
    private static readonly string[] _criteria = ["SEC-3", "PE-1", "PE-2", "SV-4"];

    [Theory, Trait("Lane", "unit")]
    [InlineData(".githooks/pre-push")]
    [InlineData(".githooks/pre-commit/README.md")]
    public void A_directory_or_unrelated_hook_does_not_pass_pre_commit(string path)
    {
        var tree = A.ReadyTemplate().Without(".pre-commit-config.yaml").With(path);
        var findings = TemplateReadiness.Evaluate(tree, HostFacts.Unknown("--no-remote"), RepoHostContract.Now);
        Assert.Equal(CriterionState.Fail, findings.Single(f => f.Criterion.Id.Value == "SV-4").State);
    }

    [Fact, Trait("Lane", "unit")]
    public void Tracked_hook_ownership_and_product_signals_unlock_level_four_offline_without_quarantine()
    {
        var tree = A.ReadyTemplate().Without(".pre-commit-config.yaml").With(".githooks/pre-commit");
        _ = tree.With(TemplateTree.Workflow, tree.ReadText(TemplateTree.Workflow)?.Replace("quarantine", "other", StringComparison.Ordinal) ?? "");
        var findings = TemplateReadiness.Evaluate(tree, HostFacts.Unknown("--no-remote"), RepoHostContract.Now);

        foreach (var id in _criteria)
        {
            var finding = findings.Single(f => f.Criterion.Id.Value == id);
            Assert.Equal(CriterionState.Pass, finding.State);
            Assert.DoesNotContain("scorer", finding.Criterion.Fix, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("evolve", finding.Criterion.Fix, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(4, ReadinessScoring.Score(findings).Level);
    }
}
