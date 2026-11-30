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

    [Fact, Trait("Lane", "unit")]
    public void A_reason_at_the_length_limit_is_valid_and_one_character_more_is_refused()
    {
        Assert.True(_validator.Validate(new KeepWorktreeRequest("/wt/a", new string('x', KeepWorktreeValidator.MaxReasonLength))).IsSuccess);
        AssertInvalid(new KeepWorktreeRequest("/wt/a", new string('x', KeepWorktreeValidator.MaxReasonLength + 1)), "at most 200");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_blank_path_is_refused() => AssertInvalid(new KeepWorktreeRequest(" ", "shots queued"), "path is required");
}
