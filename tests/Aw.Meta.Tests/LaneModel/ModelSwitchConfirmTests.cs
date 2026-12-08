using Aw.Meta.Core.Coordination;

namespace Aw.Meta.Tests.LaneModel;

public sealed class ModelSwitchConfirmTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_confirm_Claude_Code_shows_for_a_session_with_history_is_found_with_Yes_selected()
    {
        Assert.True(ModelSwitchConfirm.IsShown(LimitScreens.SwitchConfirm));
        Assert.True(ModelSwitchConfirm.YesSelected(LimitScreens.SwitchConfirm));
    }

    [Fact, Trait("Lane", "unit")]
    public void With_the_cursor_on_No_it_is_shown_but_Yes_is_not_selected()
    {
        var onNo = LimitScreens.SwitchConfirm.Replace("❯ 1. Yes", "  1. Yes", StringComparison.Ordinal).Replace("  2. No", "❯ 2. No", StringComparison.Ordinal);

        Assert.True(ModelSwitchConfirm.IsShown(onNo));
        Assert.False(ModelSwitchConfirm.YesSelected(onNo));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_confirmation_line_and_the_limit_menu_are_not_the_confirm()
    {
        Assert.False(ModelSwitchConfirm.IsShown(LimitScreens.Confirmed));
        Assert.False(ModelSwitchConfirm.IsShown(LimitScreens.Menu));
        Assert.False(ModelSwitchConfirm.YesSelected(LimitScreens.Menu));
    }

    [Fact, Trait("Lane", "unit")]
    public void Prose_that_quotes_the_choice_is_not_the_confirm()
        => Assert.False(ModelSwitchConfirm.IsShown("⏺ It asked Switching to Opus 5.5 and I said Yes, switch to it.\n" + LimitScreens.Rule + "\n❯ \n" + LimitScreens.Rule + "\n"));

    [Fact, Trait("Lane", "unit")]
    public void The_confirm_is_found_when_Claude_Code_pads_with_no_break_spaces()
    {
        var padded = LimitScreens.SwitchConfirm.Replace("  ", "\u00a0\u00a0", StringComparison.Ordinal).Replace("❯ 1.", "❯\u00a01.", StringComparison.Ordinal);

        Assert.True(ModelSwitchConfirm.IsShown(padded));
        Assert.True(ModelSwitchConfirm.YesSelected(padded));
    }
}
