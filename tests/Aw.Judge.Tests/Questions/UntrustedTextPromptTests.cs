using System.Text;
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

    [Theory]
    [InlineData(1_000)]
    [InlineData(1_001)]
    [InlineData(1_002)]
    [InlineData(1_003)]
    public void Neither_cut_splits_an_emoji(int cap)
    {
        var emoji = string.Concat(Enumerable.Repeat("\ud83d\ude00", 3_000));
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        Assert.True(strict.GetByteCount(UntrustedText.CappedPrompt($"Q\n<diff>\n{emoji}\n</diff>\nReply.", cap)) > 0);
        Assert.True(strict.GetByteCount(UntrustedText.CappedPrompt($"Q {emoji} Reply.", cap)) > 0);
    }

    [Fact]
    public void A_tag_pair_in_text_with_no_fence_leaves_the_end_as_it_was()
    {
        var prompt = $"{new string('x', 5_000)}\n<diff>\nthe verdict line {new string('a', 1_000)}\n</diff>\nQuestion?";

        var capped = UntrustedText.CappedPrompt(prompt, 3_000);

        Assert.EndsWith(prompt[^1_500..], capped, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fixed_part_over_the_cap_keeps_the_end_of_the_prompt()
    {
        var prompt = $"{new string('f', 5_000)}\n<diff>\n{new string('d', 5_000)}\n</diff>\nReply.";

        var capped = UntrustedText.CappedPrompt(prompt, 4_000);

        Assert.EndsWith("\n</diff>\nReply.", capped, StringComparison.Ordinal);
        Assert.DoesNotContain("dddd", capped, StringComparison.Ordinal);
    }

    [Fact]
    public void The_options_stay_whole_while_the_facts_can_make_room()
    {
        var options = $"a: {new string('o', 1_500)}\nb: {new string('p', 1_500)}";
        var prompt = $"Q\nFact f:\n<brief>\n{new string('f', 20_000)}\n</brief>\nOptions:\n<brief>\n{options}\n</brief>\nReply.";

        var capped = UntrustedText.CappedPrompt(prompt, 5_000);

        Assert.InRange(capped.Length, 4_900, 5_000);
        Assert.EndsWith($"Options:\n<brief>\n{options}\n</brief>\nReply.", capped, StringComparison.Ordinal);
    }
}
