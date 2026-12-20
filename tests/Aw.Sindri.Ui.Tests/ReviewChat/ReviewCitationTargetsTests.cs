using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewChat;

/// <summary>What a Cmd+click lands on becomes one citation (#5525 R3): the nearest diff line, file, check or conversation line in the clicked element's chain.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewCitationTargetsTests
{
    [Fact]
    public void A_diff_line_wins_over_the_file_above_it()
    {
        var line = new ReviewDiffLineViewModel(ReviewDiffLineKind.Added, oldNumber: null, newNumber: 42, "return x;", "src/Sync.cs");

        Assert.Equal("[src/Sync.cs:42 new `return x;`]", ReviewCitationTargets.Of([line, "ignored"]));
    }

    [Fact]
    public void A_removed_line_cites_the_old_side()
    {
        var line = new ReviewDiffLineViewModel(ReviewDiffLineKind.Removed, oldNumber: 9, newNumber: null, "gone();", "src/a:b/Sync.cs");

        Assert.Equal("[src/a:b/Sync.cs:9 old `gone();`]", ReviewCitationTargets.Of([line]));
    }

    [Fact]
    public void A_conversation_line_cites_the_comment_but_another_panel_line_does_not()
    {
        var line = new ReviewPanelLine("sam", "Guard the null.", Url: null, StateGlyph.None);
        var conversation = new ReviewPanelViewModel("conversation", ReviewPanelState.Ready, "t", "s", collapsed: false);
        var risk = new ReviewPanelViewModel("risk", ReviewPanelState.Ready, "t", "s", collapsed: false);

        Assert.Equal("[comment by sam: \"Guard the null.\"]", ReviewCitationTargets.Of([line, conversation]));
        Assert.Null(ReviewCitationTargets.Of([line, risk]));
    }

    [Fact]
    public void Nothing_citable_gives_null() => Assert.Null(ReviewCitationTargets.Of(["a", null, 3]));
}
