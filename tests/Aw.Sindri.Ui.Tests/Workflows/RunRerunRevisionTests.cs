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

    private async Task<WorkflowsPageViewModel> Failed(string workflow = "found")
    {
        _f.Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", workflow);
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

        Assert.Equal("Runs revision 1 again", page.Run.Failure!.RerunNoteText);
    }

    [Fact]
    public async Task The_re_run_button_names_the_failed_step()
    {
        var page = await Failed();

        Assert.Equal("Re-run Check the repos", page.Run.Failure!.RerunText);
    }

    [Fact]
    public async Task No_newer_revision_button_when_the_run_walked_the_revision_the_page_shows()
    {
        var page = await Failed();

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
        var page = await Failed("found-latest");

        await page.Run.Failure!.RunNewer(Token);

        Assert.Equal([(Slug, 2)], _f.Server.StartedRevisionRuns);
        Assert.Equal(NewRun, page.Run.Id);
    }
}
