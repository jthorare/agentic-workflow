using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Jobs;
using Aw.Sindri.Ui.Tests.Workflows;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>#3108: workflow rows, job rows, connection rows and sheet, agent session rows and the job sheet move their "N ago" text with the clock.</summary>
[Lane(TestLane.Unit)]
public sealed class AgeTickTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell(FakeTimeProvider clock)
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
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
    public Task Workflow_row_changed_and_last_run_ages_tick_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(WorkflowsFixture.Now);
        var list = WorkflowsFixture.Golden("workflows", "list-two");
        var first = list["workflows"]![0]!;   // why: the golden holds two workflows
        first["lastRun"] = new JsonObject { ["run"] = "morning-check@1:9", ["status"] = "failed", ["at"] = "2026-01-01T00:02:00.0000000Z" };
        first["recent"] = new JsonArray(new JsonObject { ["run"] = "morning-check@1:9", ["status"] = "failed", ["startedAt"] = "2026-01-01T00:02:00.0000000Z", ["seconds"] = 10 });
        _server.WorkflowsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        var shell = await Shell(clock);
        shell.GoTo(PageId.Workflows);
        await Until(() => shell.Workflows.Rows.Count == 2);
        var row = shell.Workflows.Rows.First(r => string.Equals(r.Slug, WorkflowsFixture.Slug, StringComparison.Ordinal));
        Assert.Equal("Changed by owner, 5m ago", row.ChangedText);
        Assert.Equal("Failed 3m ago", row.LastRunText);
        Assert.Contains("3m ago", row.Strip[^1].TitleLine, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(row.ChangedText, "Changed by owner, 6m ago", StringComparison.Ordinal));
        Assert.Equal("Failed 4m ago", row.LastRunText);
        Assert.Contains("4m ago", row.Strip[^1].TitleLine, StringComparison.Ordinal);
        Assert.Contains("6m ago", row.Name, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Job_row_when_text_ticks_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(JobsFixture.Now);
        var shell = await Shell(clock);
        shell.GoTo(PageId.Jobs);
        await Until(() => shell.Jobs.Rows.Count == 1);
        var row = shell.Jobs.Rows[0];
        Assert.Equal("Started 5m ago", row.WhenText);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(row.WhenText, "Started 6m ago", StringComparison.Ordinal));
        Assert.Contains("Started 6m ago", row.Name, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Connection_row_and_sheet_refreshed_age_tick_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(JobsFixture.Now);
        _ = _server.SeedConnection(FakeSindriApi.ConnectionRow("linear:work") with { LastRefreshedAt = clock.GetUtcNow() - TimeSpan.FromMinutes(5) });
        var shell = await Shell(clock);
        shell.GoTo(PageId.Connections);
        await Until(() => shell.Connections.Rows.Count == 1);
        shell.Navigate(new DeepLink(DeepLinkKind.Connection, "linear:work"));
        await Until(() => shell.ConnectionSheet.Row is not null);
        var row = shell.Connections.Rows[0];
        var sheetRow = shell.ConnectionSheet.Row!;   // why: waited until non-null above
        Assert.Equal("Refreshed 5m ago", row.RefreshedText);
        Assert.Equal("Refreshed 5m ago", sheetRow.RefreshedText);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => string.Equals(row.RefreshedText, "Refreshed 6m ago", StringComparison.Ordinal));
        Assert.Equal("Refreshed 6m ago", sheetRow.RefreshedText);
    }, Token);

    [Fact]
    public Task Agent_session_row_since_age_ticks_every_second_without_waiting_for_poll() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-16T12:01:10Z", CultureInfo.InvariantCulture));
        _server.SessionAnswer = RouteAnswer.Api("sessions", "recently-ended");
        var shell = await Shell(clock);
        shell.GoTo(PageId.Agents);
        await Until(() => shell.Agents.Groups.Count == 1 && shell.Agents.Groups[0].Rows.Count == 1);
        var row = shell.Agents.Groups[0].Rows[0];
        var callsBefore = _server.SessionsCalls;
        Assert.Equal("10s", row.SinceText);

        clock.Advance(TimeSpan.FromSeconds(2));

        await Until(() => string.Equals(row.SinceText, "12s", StringComparison.Ordinal));
        Assert.Equal(callsBefore, _server.SessionsCalls);
    }, Token);

    [Fact]
    public Task Job_sheet_state_line_ticks_with_the_clock() => UiThread.Run(async () =>
    {
        var clock = new FakeTimeProvider(JobsFixture.Now);
        _server.JobAnswers[JobsFixture.Id] = RouteAnswer.Api("jobs-id", "running");
        var shell = await Shell(clock);
        shell.Navigate(new DeepLink(DeepLinkKind.Job, JobsFixture.Id));
        await Until(() => shell.JobSheet.IsShown);
        Assert.Contains("Started 5m ago", shell.JobSheet.StateLine, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(1));

        await Until(() => shell.JobSheet.StateLine.Contains("Started 6m ago", StringComparison.Ordinal));
    }, Token);
}
