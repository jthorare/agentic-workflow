using Aw.Judge.Core.Questions;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Questions;

/// <summary>The bug-fix helper stops trying when every unproven part needs a deploy, which it reads from how judge starts the reason (issue 5960).</summary>
[Lane(TestLane.Unit)]
public sealed class ResolutionCheckAfterDeployTests
{
    [Fact]
    public void The_prompt_asks_for_the_after_deploy_start_the_bug_fix_helper_reads()
    {
        var prompt = ResolutionCheckQuestion.Definition.Prompt(new ResolutionCheckInput("brief", "expected", "actual", "cause", CheckKind.Test, "1 test", BeforePassed: false, AfterPassed: true, "1 file"));

        Assert.Contains("start that reason with \"Only provable after deploy: \"", prompt, StringComparison.Ordinal);
    }
}
