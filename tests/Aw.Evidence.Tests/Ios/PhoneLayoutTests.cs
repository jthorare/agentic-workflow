using Aw.Evidence.Core.Geometry;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Lint;

namespace Aw.Evidence.Tests.Ios;

public sealed class PhoneLayoutTests
{
    private static readonly Region _line = new(18, 100, 60, 20);

    private static LintRule[] Rules(PhoneNode root, RgbaImage? frame = null, IosScreen? screen = null, IosPose pose = IosPose.Closed) =>
        [.. PhoneLayout.Check(root, frame ?? Phone.Blank(pose), screen ?? new IosScreen("x"), pose).Select(static f => f.Rule)];

    private static LintRule[] TextRules(uint color, Region ink, bool enabled = true) =>
        Rules(Phone.Screen(IosPose.Closed, Phone.Node("TextBlock", _line, "Hello", enabled: enabled)), Phone.Drawn(IosPose.Closed, (ink, color)));

    [Fact, Trait("Lane", "unit")]
    public void A_control_under_44_points_either_way_is_found_and_one_of_44_is_not()
    {
        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(0, 0, 44, 44)))));
        Assert.Equal([LintRule.TouchTarget], Rules(Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(0, 0, 100, 43)))));
        Assert.Equal([LintRule.TouchTarget], Rules(Phone.Screen(IosPose.Closed, Phone.Node("ToggleButton", new Region(0, 0, 43, 100)))));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_hidden_control_and_one_that_is_scrolled_half_out_of_the_list_have_no_size_to_judge()
    {
        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(0, 0, 10, 10), visible: false))));
        var list = Phone.Node("ScrollContentPresenter", new Region(0, 100, 300, 100), children: [Phone.Node("Button", new Region(0, 180, 300, 40)), Phone.Node("Button", new Region(0, 260, 300, 40))]);
        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, list)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Text_under_4_5_to_1_is_found_unless_it_is_disabled()
    {
        var letters = new Region(20, 104, 10, 10);

        Assert.Empty(TextRules(Phone.Light, letters));
        Assert.Equal([LintRule.LowContrast], TextRules(0x606060FF, letters));
        Assert.Empty(TextRules(0x606060FF, letters, enabled: false));
    }

    [Fact, Trait("Lane", "unit")]
    public void Letters_that_reach_the_last_row_are_cut()
    {
        Assert.Equal([LintRule.SlicedText], TextRules(Phone.Light, new Region(20, 104, 10, 16)));
        Assert.Empty(TextRules(Phone.Light, new Region(20, 104, 10, 15)));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_end_of_a_badge_or_a_line_under_the_text_is_no_letter()
    {
        Assert.Empty(TextRules(Phone.Light, new Region(0, 110, 22, 30)));
        Assert.Empty(TextRules(Phone.Light, new Region(74, 110, 40, 30)));
        Assert.Empty(TextRules(Phone.Light, new Region(0, 119, 200, 2)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_text_that_ends_between_two_rows_of_pixels_owns_the_lower_one()
    {
        var text = Phone.Node("TextBlock", _line, "Projects") with { Y = 100.4 };

        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, text), Phone.Drawn(IosPose.Closed, (new Region(20, 104, 10, 16), Phone.Light))));
        Assert.Equal([LintRule.SlicedText], Rules(Phone.Screen(IosPose.Closed, text), Phone.Drawn(IosPose.Closed, (new Region(20, 104, 10, 17), Phone.Light))));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_first_card_may_start_at_the_limit_and_no_lower_and_has_to_be_there()
    {
        static PhoneNode Board(int top) => Phone.Screen(
            IosPose.Closed, Phone.Node("Button", new Region(0, 0, 100, 44)), Phone.Node("PickList", new Region(0, top, 300, 200), name: "Rows", children: [Phone.Node("Button", new Region(0, top, 300, 60))]));
        var screen = new IosScreen("x", new IosFirstCard("Rows", 130));

        Assert.Empty(Rules(Board(130), screen: screen));
        Assert.Equal([LintRule.FirstCard], Rules(Board(131), screen: screen));
        Assert.Equal([LintRule.FirstCard], Rules(Phone.Screen(IosPose.Closed), screen: screen));
        Assert.Empty(Rules(Board(131), screen: new IosScreen("x", new IosFirstCard("Rows", 130, [IosPose.Open]))));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_app_and_the_picture_must_have_the_size_of_the_pose()
    {
        Assert.Equal([LintRule.ScreenSize], Rules(Phone.Screen(IosPose.Open)));
        Assert.Equal([LintRule.ScreenSize], Rules(Phone.Screen(IosPose.Closed), Phone.Blank(IosPose.Open)));
        Assert.Empty(Rules(Phone.Screen(IosPose.Open), pose: IosPose.Open));
    }

    [Fact, Trait("Lane", "unit")]
    public void Rows_that_touch_do_not_overlap()
    {
        var row = Phone.Node("Button", new Region(10, 0, 100, 44));

        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, row with { Height = 60.3333 }, row with { Y = 60.3330 })));
        Assert.Equal([LintRule.Overlap], Rules(Phone.Screen(IosPose.Closed, row with { Height = 60 }, row with { Y = 58 })));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_card_that_scrolls_under_the_tab_bar_does_not_overlap_it()
    {
        var list = Phone.Node("ScrollContentPresenter", new Region(0, 100, 380, 490), children: [Phone.Node("Button", new Region(0, 500, 380, 180))]);

        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(0, 592, 76, 52)), list)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Overlap_and_the_right_edge_fail_a_frame_and_edges_almost_in_line_are_advice()
    {
        var findings = PhoneLayout.Check(
            Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(10, 0, 100, 44)), Phone.Node("Button", new Region(12, 40, 460, 44))), Phone.Blank(IosPose.Closed), new IosScreen("x"), IosPose.Closed);

        Assert.Equal([LintRule.Overlap, LintRule.PhoneOverflow], findings.Where(static f => !PhoneLayout.IsAdvice(f)).Select(static f => f.Rule));
        Assert.Equal([LintRule.MisalignedEdge], findings.Where(PhoneLayout.IsAdvice).Select(static f => f.Rule));
    }

    [Fact, Trait("Lane", "unit")]
    public void Nothing_may_reach_under_the_time_and_the_battery()
    {
        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(282, 100, 100, 44)))));
        Assert.Equal([LintRule.StatusColumn], Rules(Phone.Screen(IosPose.Closed, Phone.Node("Button", new Region(283, 100, 100, 44)))));
        Assert.Equal([LintRule.StatusColumn], Rules(Phone.Screen(IosPose.Open, Phone.Node("Button", new Region(800, 100, 100, 44))), pose: IosPose.Open));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_control_half_outside_the_screen_is_cut_unless_a_list_scrolls_it()
    {
        var low = Phone.Node("Button", new Region(0, 650, 100, 44));
        var list = Phone.Node("ScrollContentPresenter", new Region(0, 100, 380, 578), children: [low]);

        Assert.Equal([LintRule.CutByScreen], Rules(Phone.Screen(IosPose.Closed, low)));
        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, list)));
        Assert.Equal([LintRule.CutByScreen], Rules(Phone.Screen(IosPose.Closed, low with { X = -5, Y = 100 })));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_button_over_a_text_beside_it_overlaps_and_a_button_s_own_text_does_not()
    {
        var title = Phone.Node("TextBlock", new Region(100, 10, 200, 20), "Retry the order export");
        var button = Phone.Node("Button", new Region(280, 0, 44, 44), children: [Phone.Node("TextBlock", new Region(290, 10, 20, 20), "x")]);

        Assert.Equal([LintRule.Overlap], Rules(Phone.Screen(IosPose.Closed, title, button)));
        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, title with { Width = 170 }, button)));
    }

    [Fact, Trait("Lane", "unit")]
    public void What_an_open_sheet_covers_is_not_judged_and_what_is_in_it_is()
    {
        var tab = Phone.Node("Button", new Region(0, 600, 100, 20));
        var sheet = Phone.Node("ModalSheetHost", new Region(0, 0, 466, 678), children: [Phone.Node("Button", new Region(0, 590, 100, 44))]);

        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, tab, sheet)));
        Assert.Equal([LintRule.TouchTarget], Rules(Phone.Screen(IosPose.Closed, sheet with { Children = [tab] })));
        Assert.Equal([LintRule.TouchTarget], Rules(Phone.Screen(IosPose.Closed, tab, sheet with { Visible = false })));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(300, 1)]   // in the middle of the list
    [InlineData(560, 0)]   // its last 32 points, which fade out
    public void Text_in_the_fade_at_the_foot_of_a_list_may_be_pale(int y, int found)
    {
        var list = Phone.Node("ScrollContentPresenter", new Region(0, 100, 380, 490), children: [Phone.Node("TextBlock", new Region(18, y, 60, 20), "Hello")]);

        var rules = Rules(Phone.Screen(IosPose.Closed, list), Phone.Drawn(IosPose.Closed, (new Region(20, y + 4, 10, 10), 0x606060FF)));

        Assert.Equal(Enumerable.Repeat(LintRule.LowContrast, found), rules);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_state_s_word_past_the_end_of_its_row_is_not_on_the_screen()
    {
        var row = Phone.Node("DotNameState", new Region(0, 0, 140, 44), children: [Phone.Node("TextBlock", new Region(146, 10, 50, 20), "Running")]);

        Assert.Empty(Rules(Phone.Screen(IosPose.Closed, row, Phone.Node("Button", new Region(150, 0, 44, 44)))));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_tab_that_says_it_is_coming_soon_is_a_placeholder() =>
        Assert.Equal([LintRule.UnresolvedPlaceholder], Rules(Phone.Screen(IosPose.Closed, Phone.Node("TextBlock", _line, "Phone support is coming soon."))));

    [Theory, Trait("Lane", "unit")]
    [InlineData(400, 300, 0)]   // the keyboard takes 278 points and the box is above it
    [InlineData(400, 380, 1)]   // the box ends at 424, behind the keyboard
    [InlineData(678, 300, 1)]   // the page has the whole screen: no keyboard
    public void With_the_keyboard_up_the_box_being_typed_in_has_to_be_in_sight(int page, int box, int found)
    {
        var slot = Phone.Node("ContentControl", new Region(0, 0, 381, page), name: "Slot", children: [Phone.Node("TextBox", new Region(0, box, 200, 44), name: "Host")]);

        var rules = Rules(Phone.Screen(IosPose.Closed, slot), screen: new IosScreen("x", Keyboard: "Host"));

        Assert.Equal(Enumerable.Repeat(LintRule.Keyboard, found), rules);
    }
}
