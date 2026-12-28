using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the forge's words for a check's conclusion say.</summary>
[Lane(TestLane.Unit)]
public sealed class CheckConclusionsTests
{
    [Theory]
    [InlineData("success", true)]
    [InlineData("neutral", true)]
    [InlineData("skipped", true)]
    [InlineData("failure", false)]
    [InlineData("cancelled", false)]
    [InlineData("pending", false)]
    public void Only_a_check_that_ran_without_trouble_passed(string conclusion, bool passed) => Assert.Equal(passed, CheckConclusions.IsPassed(conclusion));

    [Theory]
    [InlineData("pending", true)]
    [InlineData("", true)]
    [InlineData("success", false)]
    [InlineData("failure", false)]
    public void A_check_with_no_conclusion_is_unfinished(string conclusion, bool unfinished) => Assert.Equal(unfinished, CheckConclusions.IsUnfinished(conclusion));
}
