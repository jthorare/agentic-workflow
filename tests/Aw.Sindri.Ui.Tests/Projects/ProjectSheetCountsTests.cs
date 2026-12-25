using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using static Aw.Sindri.Ui.Tests.Projects.ProjectSheetFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>A project sheet's linked issue/PR counts, progress line and grouped open PRs (#2971).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetCountsTests
{
    private const string LedUuid = "00000000-0000-4000-8000-000000000001";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_PRs_from_truth_are_grouped_by_state_and_each_PR_opens_its_review()
    {
        _f.Serve(Led, c =>
        {
            (c["origin"], c["name"]) = ("led", "Checkout rewrite");
            c["truth"] = Truth(
                done: 5,
                total: 12,
                Pr("acme/web", 4, "Draft cleanup", "draft"),
                Pr("acme/api", 2, "Ready change", "ready"),
                Pr("acme/api", 1, "Fix payments", "ciRed"),
                Pr("acme/web", 3, "Add retries", "waiting"));
        });

        var sheet = await _f.Opened(Led, Token);
        var opened = new List<(string Repo, int Number)>();
        sheet.PrRequested += (_, e) => opened.Add((e.Repo, e.Number));

        Assert.Equal(["CI red", "Waiting on review", "Ready", "Draft"], sheet.OpenPrGroups.Select(g => g.Heading), StringComparer.Ordinal);
        var first = Assert.Single(sheet.OpenPrGroups[0].Prs);
        Assert.Equal(("acme/api#1", "acme/api#1 · Fix payments"), (first.Ref, first.Text));

        sheet.OpenPr(first);

        Assert.Equal([("acme/api", 1)], opened);
    }

    [Fact]
    public async Task The_PR_count_is_the_listed_open_PRs_without_the_drafts()
    {
        _f.Serve(Led, c =>
        {
            c["openPrs"] = 0;
            c["truth"] = Truth(done: 0, total: 0, Pr("acme/api", 1, "One", "ciRed"), Pr("acme/api", 2, "Two", "ready"), Pr("acme/api", 3, "Three", "draft"));
        });

        var sheet = await _f.Opened(Led, Token);

        Assert.Equal(("2 open PRs", true), (sheet.PrsText, sheet.CanOpenPrs));
    }

    [Fact]
    public async Task Progress_line_shows_done_over_total_items_when_truth_has_items()
    {
        _f.Serve(Led, c => c["truth"] = Truth(done: 5, total: 12));

        var sheet = await _f.Opened(Led, Token);

        Assert.Equal("Sindri work items: 5 of 12 done", sheet.ProgressText);
    }

    [Fact]
    public async Task Progress_line_is_absent_when_truth_has_no_items()
    {
        var sheet = await _f.Opened(Attached, Token);

        Assert.Null(sheet.ProgressText);
    }

    [Fact]
    public async Task Issues_count_on_a_led_project_links_to_Linear_filtered_by_that_project()
    {
        _f.Serve(Led, c => (c["origin"], c["name"], c["openIssues"]) = ("led", "Checkout rewrite", 12));
        var sheet = await _f.Opened(Led, Token);
        var asked = new List<(string Id, string Name)>();
        sheet.IssuesRequested += (_, e) => asked.Add((e.ProjectId, e.ProjectName));

        Assert.True(sheet.CanOpenIssues);
        await sheet.OpenIssues(Token);

        Assert.Equal([(LedUuid, "Checkout rewrite")], asked);
    }

    [Fact]
    public async Task Issues_count_on_an_attached_project_opens_its_Linear_link_and_counting_disables_it()
    {
        var sheet = await _f.Opened(Attached, Token);
        var asked = new List<(string Id, string Name)>();
        sheet.IssuesRequested += (_, e) => asked.Add((e.ProjectId, e.ProjectName));

        Assert.True(sheet.CanOpenIssues);
        await sheet.OpenIssues(Token);
        Assert.Equal(["https://linear.app/acme/project/5"], _f.Launcher.Opened);

        _f.Serve(Attached, c => c["counting"] = true);
        await sheet.Reload(Token);

        Assert.False(sheet.CanOpenIssues);
        await sheet.OpenIssues(Token);
        Assert.Empty(asked);
        _ = Assert.Single(_f.Launcher.Opened);
    }

    [Fact]
    public async Task PRs_count_goes_to_the_listed_PRs_and_opens_none_of_them()
    {
        _f.Serve(Led, c => c["truth"] = Truth(done: 1, total: 2, Pr("acme/api", 9, "Ready", "ready"), Pr("acme/api", 7, "Red CI", "ciRed")));
        var sheet = await _f.Opened(Led, Token);
        var (asked, opened) = (0, new List<(string Repo, int Number)>());
        sheet.OpenPrsFocusRequested += (_, _) => asked++;
        sheet.PrRequested += (_, e) => opened.Add((e.Repo, e.Number));

        Assert.True(sheet.CanOpenPrs);
        await sheet.OpenPrs(Token);

        Assert.Equal((1, 0, 0), (asked, opened.Count, _f.Launcher.Opened.Count));
    }

    [Fact]
    public async Task PRs_count_with_no_listed_PR_opens_the_one_repo_and_is_no_link_for_several()
    {
        _f.Serve(Attached, c =>
        {
            c["openPrs"] = 1;
            c["repos"] = new JsonArray("acme/web");
            c["truth"] = Truth(done: 0, total: 0);
        });
        var sheet = await _f.Opened(Attached, Token);

        Assert.True(sheet.CanOpenPrs);
        await sheet.OpenPrs(Token);
        Assert.Equal(["https://github.com/acme/web/pulls"], _f.Launcher.Opened);

        _f.Serve(Attached, c =>
        {
            c["openPrs"] = 3;
            c["repos"] = new JsonArray("acme/web", "acme/api");
            c["truth"] = Truth(done: 0, total: 0);
        });
        await sheet.Reload(Token);

        Assert.False(sheet.CanOpenPrs);
    }

    [Fact]
    public async Task A_refresh_keeps_the_PR_rows_and_their_groups()
    {
        _f.Serve(Led, c => c["truth"] = Truth(done: 1, total: 2, Pr("acme/api", 9, "Ready", "ready"), Pr("acme/api", 5, "Needs review", "waiting")));
        var sheet = await _f.Opened(Led, Token);
        var group = sheet.OpenPrGroups[0];
        var item = group.Prs[0];

        _f.Serve(Led, c => c["truth"] = Truth(done: 1, total: 2, Pr("acme/api", 9, "Ready", "ready"), Pr("acme/api", 5, "Needs review (v2)", "waiting")));
        await sheet.Refresh(ProjectsFixture.Url, Token);

        Assert.Same(group, sheet.OpenPrGroups[0]);
        Assert.Same(item, sheet.OpenPrGroups[0].Prs[0]);
        Assert.Equal("acme/api#5 · Needs review (v2)", item.Text);
    }

    [Fact]
    public Task Shell_opens_Linear_filtered_by_project_from_the_issues_count_and_opens_Reviews_from_a_PR() => UiThread.Run(async () =>
    {
        var server = new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
        var one = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!.AsObject();   // why: the golden is a JSON object
        var card = one["project"]!.AsObject();   // why: the golden carries a project object
        (card["id"], card["origin"], card["name"], card["openIssues"], card["openPrs"]) = (Led, "led", "Checkout rewrite", 12, 1);
        card["truth"] = Truth(done: 3, total: 6, Pr("acme/api", 11, "Fix checkout", "ciRed"));
        server.ProjectAnswers[Led] = new RouteAnswer(HttpStatusCode.OK, one.ToJsonString());

        var shell = await ConnectedShell(server, Token);
        shell.Linear.Filter("team").Offer("ENG", "ENG");
        shell.Linear.Filter("team").Pick("ENG");
        Assert.Equal("ENG", shell.Linear.Filter("team").Value);

        shell.Navigate(new DeepLink(DeepLinkKind.Project, Subject(Led)));
        await Until(() => shell.ProjectSheet.IsShown, Token);
        shell.ProjectSheet.BeginEdit();
        var saved = shell.ProjectSheet.EditNotes;
        shell.ProjectSheet.EditNotes = "half a sentence";

        await shell.ProjectSheet.OpenIssues(Token);

        Assert.Equal((true, "half a sentence"), (shell.IsSheetOpen, shell.ProjectSheet.EditNotes));
        Assert.DoesNotContain(server.LinearQueries, q => string.Equals(q.Project, LedUuid, StringComparison.Ordinal));   // why: the Todo panel's 'From elsewhere' reads Linear on its own, at any time
        shell.ProjectSheet.EditNotes = saved;   // why: the card has notes, so an emptied box still counts as typed

        await shell.ProjectSheet.OpenIssues(Token);
        await Until(() => server.LinearQueries.Any(q => string.Equals(q.Project, LedUuid, StringComparison.Ordinal)), Token);
        Assert.Equal((PageId.Work, true, false, null, LedUuid), (shell.CurrentPage, shell.Linear.IsLinear, shell.IsSheetOpen, shell.Linear.Filter("team").Value, shell.Linear.Filter("project").Value));
        Assert.Contains(server.LinearQueries, q => string.Equals(q.Project, LedUuid, StringComparison.Ordinal) && q.Team is null);

        shell.Navigate(new DeepLink(DeepLinkKind.Project, Subject(Led)));
        await Until(() => shell.ProjectSheet.IsShown, Token);

        shell.ProjectSheet.OpenPr(shell.ProjectSheet.OpenPrGroups[0].Prs[0]);
        await Until(() => server.ReviewPageReads.Count > 0, Token);
        Assert.Equal((PageId.Reviews, true, false), (shell.CurrentPage, shell.IsReviewPageShown, shell.IsSheetOpen));
        Assert.Equal([("acme/api", 11)], server.ReviewPageReads);
    }, Token);
}
