using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

// A Mate in Rex whose prompt has no frame, where a numbered answer looks like a list to pick from (issue 7127).
public sealed partial class MateTerminalRexTests
{
    private const string UnframedEmpty = "\u203a \n\n  model \u00b7 dir\n";

    [Fact]
    public async Task A_numbered_question_with_nothing_below_it_gets_no_enter()
    {
        const string asked = "  Do you want to proceed?\n\u203a 1. Yes\n";

        Assert.Equal(MateSend.Uncertain, await Type("1. Yes", UnframedEmpty, asked, asked, asked, asked));
        Assert.DoesNotContain("send-key", Verbs, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("  model \u00b7 dir\n")]
    [InlineData("  tab to queue message\n")]
    public async Task A_numbered_answer_over_a_footer_gets_enter(string footer)
    {
        Assert.Equal(MateSend.Sent, await Type("1. yes 2. no", UnframedEmpty, "\u203a 1. yes 2. no\n\n" + footer, UnframedEmpty));
        Assert.Contains("send-key", Verbs, StringComparer.Ordinal);
    }
}
