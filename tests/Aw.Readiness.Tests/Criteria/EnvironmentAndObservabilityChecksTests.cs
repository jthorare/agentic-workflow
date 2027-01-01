using Aw.Readiness.Core;
using Aw.Readiness.Core.Criteria;
using Aw.Readiness.Core.Ports;
using Aw.Readiness.Testing;

namespace Aw.Readiness.Tests.Criteria;

public sealed class EnvironmentAndObservabilityChecksTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(null, true)]
    [InlineData("language_servers:\n  - python\n  - csharp # active", true)]
    [InlineData("language_servers: [csharp]", false)]
    [InlineData("language_servers:\n  - csharp#disabled", false)]
    [InlineData("language_servers:#disabled\n  - csharp", false)]
    [InlineData("languages:\n  - csharp", false)]
    [InlineData("language_servers:\n  # - csharp\n  - csharp_omnisharp\nother:\n  - csharp", false)]
    public void De3_checks_the_csharp_block_entry_only_when_configured(string? config, bool passes)
    {
        var tree = A.ReadyTemplate().Without(".serena/project.yml");
        if (config is not null)
        {
            _ = tree.With(".serena/project.yml", config);
        }

        var result = TemplateReadiness.Evaluate(tree, HostFacts.Unknown("--no-remote"), RepoHostContract.Now);
        Assert.Equal(passes ? CriterionState.Pass : CriterionState.Fail, result.Single(f => f.Criterion.Id.Value == "DE-3").State);
    }
}
