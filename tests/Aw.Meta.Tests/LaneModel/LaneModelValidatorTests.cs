using Aw.Meta.Core;
using Aw.Meta.Features.LaneModel;

namespace Aw.Meta.Tests.LaneModel;

public sealed class LaneModelValidatorTests
{
    private static LaneModelRequest Request(string lane = "api", string model = "claude-opus-5-5", string? text = null) => new(lane, model, text, NoResume: false, DryRun: false);

    [Fact, Trait("Lane", "unit")]
    public void A_lane_and_a_model_are_valid()
    => Assert.True(new LaneModelValidator().Validate(Request()).IsSuccess);

    [Theory, Trait("Lane", "unit")]
    [InlineData("", "claude-opus-5-5")]
    [InlineData("api", "")]
    [InlineData("api", " ")]
    public void A_missing_lane_or_model_is_refused(string lane, string model)
    {
        var result = new LaneModelValidator().Validate(Request(lane, model));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.Invalid.Code, result.Error.Code);
    }

    // The model is typed into another session's pane: a space, a line break or a control character would type a different command.
    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-opus-5-5 --help")]
    [InlineData("claude-opus-5-5\nrm -rf")]
    [InlineData("claude-opus-5-5\0")]
    [InlineData("claude\topus")]
    public void A_model_with_a_space_or_control_character_is_refused(string model)
    {
        var result = new LaneModelValidator().Validate(Request(model: model));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.Invalid.Code, result.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("continue\nand then something else")]
    [InlineData("continue\0")]
    [InlineData("   ")]
    public void A_resume_line_that_is_blank_or_has_a_line_break_or_control_character_is_refused(string text)
    {
        var result = new LaneModelValidator().Validate(Request(text: text));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.Invalid.Code, result.Error.Code);
    }
}
