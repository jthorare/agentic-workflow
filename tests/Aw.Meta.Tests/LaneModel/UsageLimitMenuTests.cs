using Aw.Meta.Core.Usage;

namespace Aw.Meta.Tests.LaneModel;

public sealed class UsageLimitMenuTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_menu_Claude_Code_shows_at_a_per_model_limit_is_found()
    => Assert.True(UsageLimitMenu.IsShown(LimitScreens.Menu));

    [Fact, Trait("Lane", "unit")]
    public void The_menu_is_found_with_the_cursor_on_another_choice()
    {
        var moved = LimitScreens.Menu.Replace("❯ 1. Stop", "  1. Stop", StringComparison.Ordinal).Replace("  2. Wait here", "❯ 2. Wait here", StringComparison.Ordinal);

        Assert.True(UsageLimitMenu.IsShown(moved));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_menu_is_found_under_other_pane_output()
    => Assert.True(UsageLimitMenu.IsShown("⏺ Done.\n\n" + LimitScreens.Menu + "\n"));

    [Fact, Trait("Lane", "unit")]
    public void The_limit_message_alone_is_not_the_menu()
    => Assert.False(UsageLimitMenu.IsShown("You've hit your Fable limit · resets Dec 11, 4am\n────\n❯ \n────\n"));

    [Fact, Trait("Lane", "unit")]
    public void A_line_that_only_talks_about_the_choice_is_not_the_menu()
    => Assert.False(UsageLimitMenu.IsShown("⏺ The menu says Stop and wait for limit to reset, so I stopped.\n────\n❯ \n────\n"));

    [Fact, Trait("Lane", "unit")]
    public void An_empty_pane_is_not_the_menu()
    => Assert.False(UsageLimitMenu.IsShown(string.Empty));

    [Fact, Trait("Lane", "unit")]
    public void The_menu_is_found_when_Claude_Code_pads_with_no_break_spaces()
        => Assert.True(UsageLimitMenu.IsShown(LimitScreens.Menu.Replace("  ", "\u00a0\u00a0", StringComparison.Ordinal).Replace("❯ ", "❯\u00a0", StringComparison.Ordinal)));
}
