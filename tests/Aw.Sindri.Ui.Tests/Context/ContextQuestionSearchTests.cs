using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A question, or a word the exact read refuses with no choices, lists its ranked matches when the whole map is ready (#3084, #2809); no hits is a plain miss line, never the red banner.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextQuestionSearchTests
{
    private const string Question = "add a doctor check that warns when the Temporal dev server is old";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ContextPageViewModel Page(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    private static RouteAnswer NoChoices() => RouteAnswer.Problem(HttpStatusCode.NotFound, "SND-CONTEXT-003", "No such anchor.");

    private static RouteAnswer Hits(params (string Key, string Label)[] hits)
    {
        var rows = string.Join(',', hits.Select(h => "{\"key\":\"" + h.Key + "\",\"kind\":\"code\",\"label\":\"" + h.Label + "\",\"repo\":null,\"area\":\"feature:doctor\",\"score\":3.1,\"matched\":\"title\",\"snippet\":\"" + h.Label + "\",\"trust\":\"trusted\"}"));
        return new RouteAnswer(HttpStatusCode.OK, "{\"mapVersion\":\"v1\",\"total\":" + hits.Length + ",\"hits\":[" + rows + "]}");
    }

    // The by-feature overview past the tile line: the matches are the ranked list.
    private static RouteAnswer Overview()
    {
        var golden = GoldenFiles.Node("context-whole", "areas-over-budget");
        golden["counts"]!["nodes"] = 200;
        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }

    private static FakeSindriApi Tiles(Func<string, RouteAnswer> query, Func<ContextSearchQuery, RouteAnswer> search) => new()
    {
        QueryAnswer = query,
        LensesAnswer = _ => NoChoices(),
        ContextSearchAnswer = search,
        WholeMapAnswer = q => q switch
        {
            { Area: not null } => ContextAnswers.WholeMap(q),
            { Locate.Count: > 0 } => RouteAnswer.Api("context-whole", "locate"),
            _ => Overview(),
        },
    };

    [Fact]
    public async Task A_question_the_query_has_no_anchors_for_lists_its_ranked_matches_on_the_tiles()
    {
        var api = Tiles(_ => FakeSindriApi.QueryAnchorsBody([], []), _ => Hits(("code:src/DoctorCheck.cs", "Doctor check"), ("code:src/DoctorTemporal.cs", "Doctor Temporal")));
        var page = Page(api);
        await page.Opened(Token);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.Equal(["Doctor check", "Doctor Temporal"], page.Whole.Items.Select(i => i.Label), StringComparer.Ordinal);
        Assert.True(page.Whole.IsSearchList);
        Assert.False(page.HasProblem);
        Assert.Equal(Question, Assert.Single(api.ContextSearchAsked).Q);
    }

    [Fact]
    public async Task A_question_whose_anchors_the_map_does_not_hold_lists_its_ranked_matches()
    {
        var api = Tiles(_ => FakeSindriApi.QueryAnchorsBody(["feature:gone"], []), _ => Hits(("code:src/DoctorCheck.cs", "Doctor check")));
        var page = Page(api);
        await page.Opened(Token);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.Equal(["Doctor check"], page.Whole.Items.Select(i => i.Label), StringComparer.Ordinal);
        Assert.False(page.HasProblem);
    }

    [Fact]
    public async Task A_question_with_no_matches_says_so_in_the_plain_line_not_the_red_banner()
    {
        var api = Tiles(_ => FakeSindriApi.QueryAnchorsBody([], []), _ => Hits());
        var page = Page(api);
        await page.Opened(Token);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.True(page.IsMiss);
        Assert.False(page.ShowBanner);
        Assert.False(page.HasChoices);
    }
}
