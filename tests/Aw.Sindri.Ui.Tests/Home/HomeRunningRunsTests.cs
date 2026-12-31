using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home's Running panel counts a workflow run under way, which is no queue item (#6180).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeRunningRunsTests
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this JSON
    private const string Runs = """
        {"workflows":[{"slug":"card-plan-build","name":"Card plan and build","activeRevision":1,"latestRevision":1,"changedBy":"owner","changedAt":"2026-01-01T00:00:00Z",
          "recent":[{"run":"card-plan-build@1:2","status":"running","startedAt":"2026-01-01T00:00:00Z","seconds":null},
                    {"run":"card-plan-build@1:1","status":"succeeded","startedAt":"2026-01-01T00:00:00Z","seconds":3}]}]}
        """;
#pragma warning restore MA0136

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Fact]
    public Task Running_includes_the_working_board_agent_alongside_the_workflow() => UiThread.Run(async () =>
    {
        var list = Agents.Page.AgentsPageFixture.Golden("sessions", "fixture-three-providers");
        foreach (var session in list["sessions"]!.AsArray().OfType<JsonObject>())
        {
            session["boardAgent"] = true;
            session["title"] = "PR #42 Fix the export";
        }

        _server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        _server.RunningRunsAnswer = new RouteAnswer(HttpStatusCode.OK, Runs);
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);

        await Until(() => shell.Queue.RunRows.Count == 2);

        Assert.StartsWith("Running 2 ", shell.Queue.RunningHeader, StringComparison.Ordinal);
        var agent = Assert.Single(shell.Queue.RunRows, static r => r.Name == "PR #42 Fix the export");
        Assert.StartsWith("session/claude-code/", agent.Route, StringComparison.Ordinal);
        Assert.Equal(string.Empty, shell.Queue.RunningEmpty);
    }, Token);

    [Fact]
    public Task A_running_workflow_run_is_counted_and_listed() => UiThread.Run(async () =>
    {
        _server.RunningRunsAnswer = new RouteAnswer(HttpStatusCode.OK, Runs);
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);

        await Until(() => shell.Queue.RunRows.Count > 0);

        var row = Assert.Single(shell.Queue.RunRows);
        Assert.Equal(("card-plan-build@1:2", "Card plan and build"), (row.Run, row.Name));
        Assert.StartsWith("Running 1 ", shell.Queue.RunningHeader, StringComparison.Ordinal);
        Assert.Equal(string.Empty, shell.Queue.RunningEmpty);
    }, Token);
}
