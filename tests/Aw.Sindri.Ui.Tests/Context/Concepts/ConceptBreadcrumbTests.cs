using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>A question at the concept layer shows the concepts its anchors went through, each a link that opens it (#2974).</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptBreadcrumbTests
{
    private const string Question = "How do bills reach the calendar?";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A question that resolves to two anchors; the first sits in Sync, the second in Billing (two located entries of the golden, given concepts).
    private static FakeSindriApi Asking(params string[] anchors)
    {
        var located = JsonNode.Parse(GoldenFiles.Api("context-whole", "locate"))!;   // why: the golden is a JSON object
        var entries = located["located"]!.AsArray();
        string[] landed = ["concept:sync", "concept:billing"];
        for (var i = 0; i < entries.Count; i++)
        {
            entries[i]!["concept"] = new JsonArray(landed[i]);   // why: every located entry is an object
        }

        var api = ConceptPage.Serving(AConcepts.Three());
        api.QueryAnswer = _ => FakeSindriApi.QueryAnchorsBody(anchors, []);
        api.WholeMapAnswer = query => query.Locate.Count > 0 ? new RouteAnswer(HttpStatusCode.OK, located.ToJsonString()) : ContextAnswers.WholeMap(query);
        return api;
    }

    private static async Task<ContextPageViewModel> Asked(FakeSindriApi api)
    {
        var page = await ConceptPage.Shown(api);
        page.AnchorText = Question;
        await page.Submit(Token);
        return page;
    }

    [Fact]
    public async Task The_line_names_the_concepts_the_anchors_landed_in_in_order_joined_by_arrows()
    {
        var page = await Asked(Asking("feature:calendar.sync", "feature:billing.invoices"));

        Expect.Equal((true, "Sync > Billing"), (page.HasBreadcrumb, page.BreadcrumbText));
        Expect.Sequence(["concept:sync", "concept:billing"], page.Breadcrumb.Select(c => c.Id));
    }

    [Fact]
    public async Task Clicking_a_name_opens_that_concept()
    {
        var page = await Asked(Asking("feature:calendar.sync", "feature:billing.invoices"));

        await page.OpenCrumb(page.Breadcrumb[1].Id, Token);

        Expect.Equal(("concept:billing", false), (page.OpenedConceptId, page.HasBreadcrumb));
    }

    [Fact]
    public async Task A_search_that_found_no_anchor_has_no_line()
    {
        var page = await Asked(Asking());

        Expect.Equal((false, string.Empty), (page.HasBreadcrumb, page.BreadcrumbText));
    }

    [Fact]
    public async Task Clearing_the_concept_search_clears_the_line()
    {
        var page = await Asked(Asking("feature:calendar.sync", "feature:billing.invoices"));
        Assert.True(page.HasBreadcrumb);   // why: the line was there before it was cleared

        page.ClearSearch();

        Expect.Equal((false, string.Empty), (page.HasBreadcrumb, page.BreadcrumbText));
    }

    [Fact]
    public async Task Emptying_the_box_ends_the_search_and_clears_the_line()
    {
        var page = await Asked(Asking("feature:calendar.sync", "feature:billing.invoices"));
        Assert.True(page.HasBreadcrumb);   // why: the line was there before the box was emptied

        page.AnchorText = string.Empty;

        Assert.False(page.HasBreadcrumb);
    }
}
