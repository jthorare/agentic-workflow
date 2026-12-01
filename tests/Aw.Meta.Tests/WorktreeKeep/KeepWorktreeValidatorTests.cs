using Aw.Meta.Core;
using Aw.Meta.Features.WorktreeKeep;

namespace Aw.Meta.Tests.WorktreeKeep;

public sealed class KeepWorktreeValidatorTests
{
    private static readonly KeepWorktreeValidator _validator = new();

    private static void AssertInvalid(KeepWorktreeRequest request, string why)
    {
        var result = _validator.Validate(request);

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.Invalid.Code, result.Error.Code);
        Assert.Contains(why, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_keep_with_a_one_line_reason_is_valid() => Assert.True(_validator.Validate(new KeepWorktreeRequest("/wt/a", "shots queued")).IsSuccess);

    [Fact, Trait("Lane", "unit")]
    public void A_release_without_a_reason_is_valid() => Assert.True(_validator.Validate(new KeepWorktreeRequest("/wt/a", Release: true)).IsSuccess);

    [Fact, Trait("Lane", "unit")]
    public void A_keep_without_a_reason_is_refused() => AssertInvalid(new KeepWorktreeRequest("/wt/a"), "--reason is required");

    [Fact, Trait("Lane", "unit")]
    public void A_keep_with_a_blank_reason_is_refused() => AssertInvalid(new KeepWorktreeRequest("/wt/a", "   "), "--reason is required");

    [Fact, Trait("Lane", "unit")]
    public void A_release_with_a_reason_is_refused() => AssertInvalid(new KeepWorktreeRequest("/wt/a", "shots queued", Release: true), "can't be combined");

    [Fact, Trait("Lane", "unit")]
    public void A_reason_of_two_lines_is_refused() => AssertInvalid(new KeepWorktreeRequest("/wt/a", "shots\nqueued"), "one line");

    [Theory, Trait("Lane", "unit")]
    [InlineData("shots\u001b[31m queued", "U+001B")]
    [InlineData("shots\tqueued", "U+0009")]
    [InlineData("shots\u0000queued", "U+0000")]
    [InlineData("shots\u007fqueued", "U+007F")]
    [InlineData("shots\u0085queued", "U+0085")]
    public void A_reason_with_a_control_character_is_refused_and_the_text_names_it(string reason, string named)
    {
        AssertInvalid(new KeepWorktreeRequest("/wt/a", reason), "control character");
        AssertInvalid(new KeepWorktreeRequest("/wt/a", reason), named);
    }

    // Issue 4604: U+2028 and U+2029 are no control characters, and a terminal or a log reader still breaks the line at them.
    [Theory, Trait("Lane", "unit")]
    [InlineData("shots\u2028queued", "U+2028")]
    [InlineData("shots\u2029queued", "U+2029")]
    public void A_reason_with_a_line_or_paragraph_separator_is_refused_and_the_text_names_it_without_printing_it(string reason, string named)
    {
        var result = _validator.Validate(new KeepWorktreeRequest("/wt/a", reason));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.Invalid.Code, result.Error.Code);
        Assert.Contains("line or paragraph separator (" + named + ")", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('\u2028', result.Error.Message);
        Assert.DoesNotContain('\u2029', result.Error.Message);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_reason_with_non_ASCII_text_is_valid() => Assert.True(_validator.Validate(new KeepWorktreeRequest("/wt/a", "k\u00e4se \U0001F680 queued")).IsSuccess);

    [Fact, Trait("Lane", "unit")]
    public void A_reason_at_the_length_limit_is_valid_and_one_character_more_is_refused()
    {
        Assert.True(_validator.Validate(new KeepWorktreeRequest("/wt/a", new string('x', KeepWorktreeValidator.MaxReasonLength))).IsSuccess);
        AssertInvalid(new KeepWorktreeRequest("/wt/a", new string('x', KeepWorktreeValidator.MaxReasonLength + 1)), "at most 200");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_blank_path_is_refused() => AssertInvalid(new KeepWorktreeRequest(" ", "shots queued"), "path is required");
}
