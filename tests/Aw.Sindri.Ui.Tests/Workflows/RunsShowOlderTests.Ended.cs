using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>An older run that ends while it is on screen keeps how it ended.</summary>
public sealed partial class RunsShowOlderTests
{
    [Fact]
    public async Task An_older_run_that_ends_without_doing_the_work_is_not_redrawn_as_Succeeded()
    {
        ServeNewest(more: true, (5, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (4, "running"));
        var runs = await Opened();
        await runs.ShowMore(Url, Token);
        var ended = new WorkflowRunView(At(4), Slug, 1, "succeeded", Trigger: null, Outputs: null, Error: null, ItemId: null, Now.AddMinutes(-4), Now, [])
        {
            Outcome = new RunOutcomeView("stopped", "Stopped at Review the plan.", "person"),
        };

        runs.Reread(At(4), ended);

        Assert.Equal("Stopped", runs.Rows[^1].ChipWord);
    }
}
