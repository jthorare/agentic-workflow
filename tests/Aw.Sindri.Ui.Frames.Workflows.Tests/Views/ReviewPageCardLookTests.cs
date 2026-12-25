using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.ReviewPage;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Issue 2793: review PR cards step onto Surface1 with no border, Space.LG padding, PanelGap spacing, plain SectionTitle headers with fold cues and hover/press lift, collapsed empty sections, and each status said once.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewPageCardLookTests : ReviewPageFrameHost
{
    private static Color TokenColor(Window window, string key) =>
        Assert.IsType<ISolidColorBrush>(window.TryFindResource(key, window.ActualThemeVariant, out var brush) ? brush : null, exactMatch: false).Color;

    private static List<Border> VisibleCards(Visual column) =>
        [.. column.GetVisualDescendants().OfType<Border>().Where(static b => string.Equals(b.Name, "ReviewPanelCard", StringComparison.Ordinal) && b.IsEffectivelyVisible)];

    private static int VisibleTextCount(Visual within, string text) =>
        within.GetVisualDescendants().OfType<TextBlock>().Count(t => t.IsEffectivelyVisible && string.Equals(t.Text, text, StringComparison.Ordinal));

    private static void AssertTransparent(IBrush? brush)
    {
        if (brush is not null)
        {
            Assert.Equal(0, Assert.IsType<ISolidColorBrush>(brush, exactMatch: false).Color.A);
        }
    }

    private static void AssertPlainHeaderButton(Window window, Button button)
    {
        var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().First(static p => string.Equals(p.Name, "PART_ContentPresenter", StringComparison.Ordinal));
        var pseudo = (IPseudoClasses)button.Classes;
        Assert.Equal(default, button.BorderThickness);
        Assert.Equal(default, presenter.BorderThickness);
        AssertTransparent(button.Background);
        AssertTransparent(button.BorderBrush);
        AssertTransparent(presenter.Background);
        AssertTransparent(presenter.BorderBrush);

        try
        {
            pseudo.Set(":pointerover", value: true);
            Assert.Equal(TokenColor(window, "Brush.Clickable.Hover"), Assert.IsType<ISolidColorBrush>(presenter.Background, exactMatch: false).Color);
            AssertTransparent(presenter.BorderBrush);
            pseudo.Set(":pointerover", value: false);

            pseudo.Set(":pressed", value: true);
            Assert.Equal(TokenColor(window, "Brush.Clickable.Pressed"), Assert.IsType<ISolidColorBrush>(presenter.Background, exactMatch: false).Color);
            AssertTransparent(presenter.BorderBrush);
        }
        finally
        {
            pseudo.Set(":pointerover", value: false);
            pseudo.Set(":pressed", value: false);
        }
    }

    [Fact]
    public Task Panel_cards_use_Surface1_with_no_border_Space_LG_padding_PanelGap_between_them_and_plain_section_title_headers() => OnUi(async () =>
    {
        var (window, _) = await OnPage(1280);
        var surface1 = TokenColor(window, "Brush.Surface1");
        var cards = VisibleCards(Named<Control>(window, "ReviewPanelColumn"));

        Assert.Equal(7, cards.Count);
        foreach (var card in cards)
        {
            Assert.Equal(surface1, Assert.IsType<ISolidColorBrush>(card.Background, exactMatch: false).Color);
            Assert.Equal(default, card.BorderThickness);
            Assert.Equal(new Thickness(24), card.Padding);
            var header = card.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "ReviewPanelHeader", StringComparison.Ordinal));
            AssertPlainHeaderButton(window, header);
            Assert.Equal(default, header.Padding);
            var title = Assert.Single(header.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && !string.Equals(t.Name, "ReviewPanelFold", StringComparison.Ordinal));
            var fold = header.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "ReviewPanelFold", StringComparison.Ordinal));
            Assert.Contains("section-title", title.Classes, StringComparer.Ordinal);
            Assert.Equal("▾", fold.Text);
            Assert.Equal(title.Text + ", expanded", AutomationProperties.GetName(header));
        }

        for (var i = 1; i < cards.Count; i++)
        {
            var gap = Origin(cards[i], window).Y - (Origin(cards[i - 1], window).Y + cards[i - 1].Bounds.Height);
            Assert.True(gap >= 15.5, string.Create(CultureInfo.InvariantCulture, $"card gap {gap} is under Size.PanelGap 16"));
        }
    });

    [Fact]
    public Task Collapsed_cards_at_1000_show_the_folded_chevron_and_collapsed_accessible_name() => OnUi(async () =>
    {
        var (window, _) = await OnPage(1000);
        var cards = VisibleCards(Named<Control>(window, "ReviewPanelColumn"));
        var riskHeader = cards.SelectMany(static c => c.GetVisualDescendants().OfType<Button>())
            .Single(static b => string.Equals(b.Name, "ReviewPanelHeader", StringComparison.Ordinal) && string.Equals(b.Tag as string, "risk", StringComparison.Ordinal));
        var fold = riskHeader.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "ReviewPanelFold", StringComparison.Ordinal));

        Assert.Equal("▸", fold.Text);
        Assert.Equal("Risk, collapsed", AutomationProperties.GetName(riskHeader));
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task Empty_sections_collapse_to_one_muted_line_each_status_appears_once_and_the_diff_starts_in_the_first_screen(double width) => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewPageFixture.FixtureMixJson());
        var (window, _) = await OnPage(width);
        var root = Named<Control>(window, "ReviewPageRoot");
        var column = Named<Control>(window, "ReviewPanelColumn");
        var diff = Named<Control>(window, "ReviewDiffPane");

        Assert.Equal(2, VisibleCards(column).Count);
        var emptyLine = Named<TextBlock>(window, "ReviewEmptyPanelsLine");
        Assert.True(emptyLine.IsEffectivelyVisible);
        Assert.Equal("Not on this PR: test plan, evidence, conversation", emptyLine.Text);
        Assert.Equal((1, 0, 1, 0), (VisibleTextCount(root, "No required checks"), VisibleTextCount(root, "No required checks for this project"), VisibleTextCount(root, "No doc named"), VisibleTextCount(root, "This PR names no design doc")));
        Assert.Equal((1, 1), (VisibleTextCount(root, "1 risky file"), VisibleTextCount(root, "1 failing")));
        List<Button> segments = [.. root.GetVisualDescendants().OfType<Button>().Where(static b => string.Equals(b.Name, "ReviewStripSegment", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        Assert.Equal([false, false, true, true], segments.Select(static s => s.IsEnabled));
        Assert.True(Origin(diff, window).Y < 900, string.Create(CultureInfo.InvariantCulture, $"diff starts at y={Origin(diff, window).Y}, below the first screen"));
    });

    [Fact]
    public Task Reloading_a_mixed_PR_focuses_the_first_jumpable_strip_segment_instead_of_a_muted_empty_pill() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewPageFixture.FixtureMixJson());
        var (window, shell) = await OnPage(1280);

        await shell.ReviewPage.Reload(Token);

        await Until(window, () => window.GetVisualDescendants().OfType<Button>().Any(static b => string.Equals(b.Name, "ReviewStripSegment", StringComparison.Ordinal) && b.IsFocused && b.DataContext is ReviewStripSegmentViewModel segment && string.Equals(segment.Panel, "risk", StringComparison.Ordinal)), "StripFirst never skipped the disabled empty pills");
    });

    [Fact]
    public Task A_full_PR_says_each_strip_status_once_and_does_not_repeat_doc_claims_in_the_card() => OnUi(async () =>
    {
        var (window, _) = await OnPage(1280);
        var root = Named<Control>(window, "ReviewPageRoot");

        Assert.Equal((1, 1, 1, 1), (VisibleTextCount(root, "4 open"), VisibleTextCount(root, "Covers Ph5, REQ-E3"), VisibleTextCount(root, "1 risky file"), VisibleTextCount(root, "1 failing")));
    });

    [Fact]
    public Task The_review_guide_card_uses_Surface1_with_no_border_and_plain_section_title() => OnUi(async () =>
    {
        var json = ReviewPageFixture.Golden("full");
        json["guide"] = new JsonObject
        {
            ["source"] = "jev",
            ["model"] = "jev-1.16.0",
            ["sections"] = new JsonArray(new JsonObject
            {
                ["key"] = "mustReview",
                ["title"] = "Must review",
                ["priority"] = "mustReview",
                ["summary"] = "1 file · +4 -1",
                ["folded"] = false,
                ["paths"] = new JsonArray("src/Api/A/A.Core/X.cs"),
                ["risks"] = new JsonArray(),
            }),
        };
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, json.ToJsonString());
        var (window, _) = await OnPage(1280);

        var guide = Named<Border>(window, "ReviewGuidePanel");
        Assert.True(guide.IsEffectivelyVisible);
        Assert.Equal(TokenColor(window, "Brush.Surface1"), Assert.IsType<ISolidColorBrush>(guide.Background, exactMatch: false).Color);
        Assert.Equal(default, guide.BorderThickness);
        Assert.Equal(new Thickness(24), guide.Padding);
        var title = guide.GetVisualDescendants().OfType<TextBlock>().First(static t => string.Equals(t.Text, "Review guide", StringComparison.Ordinal));
        Assert.Contains("section-title", title.Classes, StringComparer.Ordinal);
        AssertPlainHeaderButton(window, guide.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "ReviewGuideSectionButton", StringComparison.Ordinal)));
    });
}
