using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3080: "Started 2m ago" / "Ended 5m ago" on a run row and on the run page move with the clock.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsLiveTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
    private readonly FakeTimeProvider _clock = new(WorkflowsFixture.Now);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _server.WorkflowAnswers[WorkflowsFixture.Slug] = RouteAnswer.Api("workflows-slug", "found");
        _server.WorkflowRunsAnswers[WorkflowsFixture.Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        _server.WorkflowRunAnswers[WorkflowsFixture.RunId] = RouteAnswer.Api("workflow-runs-run", "finished");
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        shell.GoTo(PageId.Workflows);
        await Until(() => shell.Workflows.Rows.Count == 2);
        await shell.Workflows.OpenWorkflow(WorkflowsFixture.Slug, Token);
        return shell;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Fact]
    public Task Started_ago_ticks_as_the_clock_moves() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        var before = shell.Workflows.Runs.Rows[0].WhenText;
        var cell = shell.Workflows.Runs.Rows[0].TimeText;
        Assert.StartsWith("Started ", before, StringComparison.Ordinal);

        _clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => !string.Equals(shell.Workflows.Runs.Rows[0].WhenText, before, StringComparison.Ordinal));
        Assert.StartsWith("Started ", shell.Workflows.Runs.Rows[0].WhenText, StringComparison.Ordinal);
        Assert.NotEqual(cell, shell.Workflows.Runs.Rows[0].TimeText, StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Ended_ago_on_the_run_page_ticks() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        await shell.Workflows.OpenRun(WorkflowsFixture.RunId, Token);
        var before = shell.Workflows.Run.WhenText;
        Assert.StartsWith("Ended ", before, StringComparison.Ordinal);

        _clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => !string.Equals(shell.Workflows.Run.WhenText, before, StringComparison.Ordinal));
        Assert.StartsWith("Ended ", shell.Workflows.Run.WhenText, StringComparison.Ordinal);
    }, Token);
}
