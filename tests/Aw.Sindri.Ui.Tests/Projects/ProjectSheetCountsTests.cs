using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>A project sheet's linked issue/PR counts, progress line and grouped open PRs (#2971).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetCountsTests
{
    private const string LedUuid = "00000000-0000-4000-8000-000000000001";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Pr(string repo, int number, string title, string state) => new()
    {
        ["url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/{repo}/pull/{number}"),
        ["repo"] = repo,
        ["number"] = number,
        ["title"] = title,
        ["state"] = state,
        ["decidedAt"] = null,
        ["waitingOn"] = null,
    };

    private static JsonObject Truth(int done, int total, params JsonObject[] prs) => new()
    {
        ["openPrs"] = new JsonArray(prs),
        ["openItems"] = total - done,
        ["doneItems"] = done,
        ["totalItems"] = total,
        ["runningAgents"] = 0,
        ["health"] = null,
        ["blockedOnYou"] = false,
    };

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Open_PRs_from_truth_are_grouped_by_state_and_each_PR_opens_its_review()
    {
        _f.Serve(ProjectSheetFixture.Led, c =>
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

        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        var opened = new List<(string Repo, int Number)>();
        sheet.PrRequested += (_, e) => opened.Add((e.Repo, e.Number));

        Assert.Equal(["CI red", "Waiting on review", "Ready", "Draft"], sheet.OpenPrGroups.Select(g => g.Heading), StringComparer.Ordinal);
        var first = Assert.Single(sheet.OpenPrGroups[0].Prs);
        Assert.Equal(("acme/api#1", "acme/api#1 · Fix payments"), (first.Ref, first.Text));

        sheet.OpenPr(first);

        Assert.Equal([("acme/api", 1)], opened);
    }

    [Fact]
    public async Task Progress_line_shows_done_over_total_items_when_truth_has_items()
    {
        _f.Serve(ProjectSheetFixture.Led, c => c["truth"] = Truth(done: 5, total: 12));

        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);

        Assert.Equal("5/12 items done", sheet.ProgressText);
    }

    [Fact]
    public async Task Progress_line_is_absent_when_truth_has_no_items()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Null(sheet.ProgressText);
    }

    [Fact]
    public async Task Issues_count_on_a_led_project_links_to_Linear_filtered_by_that_project()
    {
        _f.Serve(ProjectSheetFixture.Led, c => (c["origin"], c["name"], c["openIssues"]) = ("led", "Checkout rewrite", 12));
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        var asked = new List<(string Id, string Name)>();
        sheet.IssuesRequested += (_, e) => asked.Add((e.ProjectId, e.ProjectName));

        Assert.True(sheet.CanOpenIssues);
        await sheet.OpenIssues(Token);

        Assert.Equal([(LedUuid, "Checkout rewrite")], asked);
    }

    [Fact]
    public async Task Issues_count_on_an_attached_project_opens_its_Linear_link_and_counting_disables_it()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.True(sheet.CanOpenIssues);
        await sheet.OpenIssues(Token);
        Assert.Equal(["https://linear.app/acme/project/5"], _f.Launcher.Opened);

        _f.Serve(ProjectSheetFixture.Attached, c => c["counting"] = true);
        await sheet.Reload(Token);
        Assert.False(sheet.CanOpenIssues);
    }

    [Fact]
    public async Task PRs_count_links_to_the_first_failing_PR_else_first_open_PR_else_first_repo()
    {
        _f.Serve(ProjectSheetFixture.Led, c =>
        {
            c["openPrs"] = 2;
            c["truth"] = Truth(done: 1, total: 2, Pr("acme/api", 9, "Ready", "ready"), Pr("acme/api", 7, "Red CI", "ciRed"));
        });
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        var opened = new List<(string Repo, int Number)>();
        sheet.PrRequested += (_, e) => opened.Add((e.Repo, e.Number));

        Assert.True(sheet.CanOpenPrs);
        await sheet.OpenPrs(Token);
        Assert.Equal([("acme/api", 7)], opened);

        _f.Serve(ProjectSheetFixture.Attached, c =>
        {
            c["openPrs"] = 1;
            c["repos"] = new JsonArray("acme/web");
            c["truth"] = Truth(done: 0, total: 0);
        });
        await sheet.Open(ProjectsFixture.Url, ProjectSheetFixture.Subject(ProjectSheetFixture.Attached), Token);

        Assert.True(sheet.CanOpenPrs);
        await sheet.OpenPrs(Token);
        Assert.Equal(["https://github.com/acme/web/pulls"], _f.Launcher.Opened);
    }

    [Fact]
    public Task Shell_opens_Linear_filtered_by_project_from_the_issues_count_and_opens_Reviews_from_a_PR() => UiThread.Run(async () =>
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var server = new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
        var one = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!.AsObject();   // why: the golden is a JSON object
        var card = one["project"]!.AsObject();   // why: the golden carries a project object
        (card["id"], card["origin"], card["name"], card["openIssues"], card["openPrs"]) = (ProjectSheetFixture.Led, "led", "Checkout rewrite", 12, 1);
        card["truth"] = Truth(done: 3, total: 6, Pr("acme/api", 11, "Fix checkout", "ciRed"));
        server.ProjectAnswers[ProjectSheetFixture.Led] = new RouteAnswer(HttpStatusCode.OK, one.ToJsonString());

        var shell = new ShellViewModel(records, server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);

        shell.Navigate(new DeepLink(DeepLinkKind.Project, ProjectSheetFixture.Subject(ProjectSheetFixture.Led)));
        await Until(() => shell.ProjectSheet.IsShown);

        await shell.ProjectSheet.OpenIssues(Token);
        Assert.Equal((PageId.Work, true, false, LedUuid), (shell.CurrentPage, shell.Linear.IsLinear, shell.IsSheetOpen, shell.Linear.Filter("project").Value));

        shell.Navigate(new DeepLink(DeepLinkKind.Project, ProjectSheetFixture.Subject(ProjectSheetFixture.Led)));
        await Until(() => shell.ProjectSheet.IsShown);

        await shell.ProjectSheet.OpenPrs(Token);
        Assert.Equal((PageId.Reviews, true, false), (shell.CurrentPage, shell.IsReviewPageShown, shell.IsSheetOpen));
    }, Token);
}
