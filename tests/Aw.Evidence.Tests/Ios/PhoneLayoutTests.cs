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
}
