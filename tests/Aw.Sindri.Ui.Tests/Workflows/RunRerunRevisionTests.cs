using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #4787: a re-run keeps the source run's revision, so the failure card says which revision it runs again and, when a newer one exists, offers to run that instead.
/// The failed golden ran revision 1; the found golden shows revision 1, found-latest shows revision 2.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RunRerunRevisionTests
{
    private const string NewRun = "morning-check@2:1";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<WorkflowsPageViewModel> Failed(string workflow = "found") => Failed(RouteAnswer.Api("workflows-slug", workflow));

    // The found golden has revision 2 saved after the active 1; here nothing is saved after the revision the run walked.
    private Task<WorkflowsPageViewModel> FailedOnNewest()
    {
        var workflow = Golden("workflows-slug", "found");
        workflow["latestRevision"] = 1;
        return Failed(new RouteAnswer(HttpStatusCode.OK, workflow.ToJsonString()));
    }

    private async Task<WorkflowsPageViewModel> Failed(RouteAnswer workflow)
    {
        _f.Server.WorkflowAnswers[Slug] = workflow;
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return page;
    }

    [Fact]
    public async Task The_card_says_which_revision_the_re_run_runs_again()
    {
        var page = await Failed();

        Assert.Equal("Re-run uses revision 1, without your later edits", page.Run.Failure!.RerunNoteText);
    }

    [Fact]
    public async Task The_re_run_button_names_the_failed_step()
    {
        var page = await Failed();

        Assert.Equal("Re-run Check the repos", page.Run.Failure!.RerunText);
    }

    [Fact]
    public async Task No_newer_revision_button_when_the_run_walked_the_newest_revision()
    {
        var page = await FailedOnNewest();

        Assert.False(page.Run.Failure!.ShowRunNewer);   // guard: passes before the fix
    }

    [Fact]
    public async Task A_newer_revision_offers_to_run_it()
    {
        var page = await Failed("found-latest");

        Assert.Equal((true, "Run revision 2"), (page.Run.Failure!.ShowRunNewer, page.Run.Failure.RunNewerText));
    }

    [Fact]
    public async Task Pressing_it_starts_a_run_of_that_revision_and_opens_it()
    {
        _f.Server.StartWorkflowRunAnswer = new RouteAnswer(HttpStatusCode.OK, "{\"run\":\"" + NewRun + "\",\"status\":\"started\",\"reason\":null}");
        _f.Server.WorkflowRunAnswers[NewRun] = RouteAnswer.Api("workflow-runs-run", "running");
        var newest = Golden("workflows-slug", "found");
        newest["revision"] = 2;   // the newer revision is read first, for what it takes (issue 6397)
        _f.Server.WorkflowAtAnswers[(Slug, 2)] = new RouteAnswer(HttpStatusCode.OK, newest.ToJsonString());
        var page = await Failed("found-latest");

        await page.Run.Failure!.RunNewer(Token);

        Assert.Equal([(Slug, 2)], _f.Server.StartedRevisionRuns);
        Assert.Equal(NewRun, page.Run.Id);
    }

    // What Sindri serves for a workflow: the plain read shows the live revision (the newest when off), ?revision=latest the newest.
    private void Serve(int? active, int latest)
    {
        var live = Golden("workflows-slug", "found");
        live["activeRevision"] = active;
        live["revision"] = active ?? latest;
        live["latestRevision"] = latest;
        var newest = live.DeepClone();
        newest["revision"] = latest;
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, live.ToJsonString());
        _f.Server.WorkflowNewestAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, newest.ToJsonString());
    }

    [Fact]
    public async Task A_paused_workflow_offers_no_run_revision_button()
    {
        Serve(active: null, latest: 2);
        _f.Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Problem("workflows-slug-runs", "not-active");
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);

        Assert.False(page.Run.Failure!.ShowRunNewer);   // Start refuses a workflow that can't run, so the button would do nothing
    }

    // Real app, #4787: the runs list of a paused workflow still answers 200 (its runs stay readable), so the page's CanRun is true; only the workflow's read says it is off.
    [Fact]
    public async Task A_paused_workflow_whose_runs_still_list_offers_no_run_revision_button()
    {
        Serve(active: null, latest: 2);
        _f.Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);

        Assert.False(page.Run.Failure!.ShowRunNewer);
    }

    [Fact]
    public async Task The_offered_revision_is_the_newest_saved_one_like_Run_revision_once()
    {
        Serve(active: 2, latest: 3);
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);

        Assert.Equal("Run revision 3", page.Run.Failure!.RunNewerText);
    }

    [Fact]
    public async Task The_caption_shows_only_when_a_newer_revision_is_offered()
    {
        var same = await FailedOnNewest();
        var newer = await Failed("found-latest");

        Assert.Equal((false, true), (same.Run.Failure!.HasRerunNote, newer.Run.Failure!.HasRerunNote));
    }

    // #4825: a paused workflow can't start the newer revision, but a re-run still walks the old one, so the caption still warns about the later edits.
    [Fact]
    public async Task A_paused_workflow_with_a_newer_revision_keeps_the_caption()
    {
        Serve(active: null, latest: 2);
        _f.Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);

        Assert.Equal((true, false, "Re-run uses revision 1, without your later edits"), (page.Run.Failure!.HasRerunNote, page.Run.Failure.ShowRunNewer, page.Run.Failure.RerunNoteText));
    }
}
