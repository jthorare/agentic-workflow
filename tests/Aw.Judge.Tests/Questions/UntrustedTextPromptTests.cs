using Aw.Judge.Core.Questions;
using Aw.Kernel.Testing;

namespace Aw.Judge.Tests.Questions;

[Lane(TestLane.Unit)]
public sealed class UntrustedTextPromptTests
{
    [Fact]
    public void A_prompt_that_fits_is_unchanged()
    {
        const string prompt = "Q\n<diff>\n+x\n</diff>\nReply.";

        Assert.Equal(prompt, UntrustedText.CappedPrompt(prompt, prompt.Length));
    }

    [Fact]
    public void Only_the_longest_block_is_cut_and_every_tag_stays()
    {
        var prompt = $"Q\n<brief>\nshort brief\n</brief>\n<diff>\n{new string('d', 5_000)}\n</diff>\nReply.";

        var capped = UntrustedText.CappedPrompt(prompt, 1_000);

        Assert.InRange(capped.Length, 900, 1_000);
        Assert.StartsWith("Q\n<brief>\nshort brief\n</brief>\n<diff>\nddd", capped, StringComparison.Ordinal);
        Assert.EndsWith(" chars]\n</diff>\nReply.", capped, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tag_that_never_closes_still_leaves_the_end_of_the_prompt()
    {
        var prompt = $"Q\n<diff>\n{new string('d', 5_000)}\nReply.";

        var capped = UntrustedText.CappedPrompt(prompt, 1_000);

        Assert.InRange(capped.Length, 900, 1_050);
        Assert.EndsWith("\nReply.", capped, StringComparison.Ordinal);
    }
}
