using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>The Review Guide card on <see cref="ReviewPageViewModel"/>: Jev source label, section rows, and jumping to folded diff sections.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageGuideTests
{
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_served_jev_guide_populates_sections_and_clicking_a_folded_section_unfolds_and_focuses_it()
    {
        var page = await _f.Opened("full", json =>
        {
            var firstGroup = json["diff"]!["groups"]![0]!.AsObject();
            firstGroup["name"] = "Must review";
            firstGroup["folded"] = true;
            json["guide"] = new JsonObject
            {
                ["source"] = "jev",
                ["model"] = "jev-1.16.0",
                ["sections"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["key"] = "mustReview",
                        ["title"] = "Must review",
                        ["priority"] = "mustReview",
                        ["summary"] = "1 file · +12 -4 · auth",
                        ["folded"] = true,
                        ["paths"] = new JsonArray("src/Auth.cs"),
                        ["risks"] = new JsonArray("auth"),
                    },
                },
            };
        }, Token);

        Assert.True(page.HasGuide);
        Assert.Equal("Triaged by jev-1.16.0", page.GuideSourceText);
        var section = Assert.Single(page.GuideSections);
        Assert.Equal(("Must review", "1 file · +12 -4 · auth", true), (section.Title, section.Summary, section.IsMustReview));
        Assert.True(page.Diff.Groups[0].IsFolded);

        page.JumpToGuideSection("Must review");

        Assert.False(page.Diff.Groups[0].IsFolded);
        Assert.Equal(new ReviewFocus(ReviewFocusRegion.GroupHeader, "Must review"), page.Focus);
    }

    [Fact]
    public async Task A_page_without_a_guide_hides_the_guide_card()
    {
        var page = await _f.Opened(Token);

        Assert.False(page.HasGuide);
        Assert.Empty(page.GuideSections);
        Assert.Equal(string.Empty, page.GuideSourceText);
    }
}
