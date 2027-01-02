using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/boards/{board} as shipped: a card whose linked agent was just asked for reads as running.</summary>
public sealed class BoardStartedAgentRouteTests
{
    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_shipped_board_route_shows_the_agent_a_card_links()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var launch = LaunchId.From("LCH-" + new string('1', 32));
        var session = "claude-code/" + LaunchSessionName.For(launch);
        var board = await Id(host, "/sindri/boards", """{"name":"Work"}""", "board", human, ct);
        var card = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Ship it"}""", "card", human, ct);
        var linked = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"session","reference":"{{session}}"}""", human));
        Assert.Equal(HttpStatusCode.OK, linked.Status);
        await Record(host, EventTypes.ItemOpenRequested, new ItemOpenRequested(launch, ItemId.From("ITM-" + new string('2', 32)), LaunchMode.Open, AgentId.From("claude-code"), "click"), ct);
        await ViewScenarios.CatchUp(host, ct);

        var read = await host.Http.Ask(Get($"/sindri/boards/{board}", human));

        Assert.Equal(HttpStatusCode.OK, read.Status);
        using var doc = JsonDocument.Parse(read.Body);
        var shown = doc.RootElement.GetProperty("board").GetProperty("cards")[0];
        Assert.Equal([session], shown.GetProperty("sessions").EnumerateArray().Select(static s => s.GetString()), StringComparer.Ordinal);
        Assert.Equal((1, "Running"), (shown.GetProperty("workingSessions").GetInt32(), shown.GetProperty("status").GetProperty("word").GetString()));
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_shipped_board_route_shows_a_run_linked_by_hand()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var launch = LaunchId.From("LCH-" + new string('4', 32));
        var run = WorkflowRunId.From("build@1:42");
        var session = "claude-code/" + LaunchSessionName.For(launch);
        var board = await Id(host, "/sindri/boards", """{"name":"Work"}""", "board", human, ct);
        var card = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Ship it"}""", "card", human, ct);
        await Record(host, EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, WorkflowId.From("WF-" + new string('a', 32)), 1, """{"kind":"manual","payload":{}}""", "owner", WorkflowRunMode.Live), ct, "run");
        var started = new LaunchStarted(launch, ItemId.From("ITM-" + new string('5', 32)), LaunchMode.Open, AgentId.From("claude-code"), SessionId.From("conversation"), "tab",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:" + new string('a', 64))
        {
            Run = run.Value,
            Node = "build",
        };
        await Record(host, EventTypes.LaunchStarted, started, ct, "run");
        await ViewScenarios.CatchUp(host, ct);
        var linked = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"run","reference":"{{run.Value}}"}""", human));
        Assert.Equal(HttpStatusCode.OK, linked.Status);
        await ViewScenarios.CatchUp(host, ct);

        var read = await host.Http.Ask(Get($"/sindri/boards/{board}", human));
        var own = await host.Http.Ask(Get($"/sindri/boards/cards/{card}/agent", human));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (read.Status, own.Status));
        using var doc = JsonDocument.Parse(read.Body);
        var shown = doc.RootElement.GetProperty("board").GetProperty("cards")[0];
        Assert.Equal(run.Value, shown.GetProperty("latestRun").GetProperty("runId").GetString());
        Assert.Equal("running", shown.GetProperty("latestRun").GetProperty("status").GetString());
        Assert.Equal([session], shown.GetProperty("sessions").EnumerateArray().Select(static s => s.GetString()), StringComparer.Ordinal);
        Assert.Equal("Running", shown.GetProperty("status").GetProperty("word").GetString());
        // no real tmux runs in GoldenHost, so the seat sees the linked run's step agent as paused rather than offering a new Start
        using var seatDoc = JsonDocument.Parse(own.Body);
        var seat = seatDoc.RootElement;
        Assert.Equal(("paused", "step", "none"), (seat.GetProperty("state").GetString(), seat.GetProperty("occupant").GetString(), seat.GetProperty("route").GetString()));
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_shipped_board_route_does_not_bind_a_conflicted_or_auto_moved_run()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var board = await Id(host, "/sindri/boards", """{"name":"Work"}""", "board", human, ct);
        var holder = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Holder"}""", "card", human, ct);
        var conflicted = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Conflicted"}""", "card", human, ct);
        var autoMoved = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"AutoMoved"}""", "card", human, ct);
        var (run1, run2) = (WorkflowRunId.From("build@1:55"), WorkflowRunId.From("build@1:56"));
        var wf = WorkflowId.From("WF-" + new string('a', 32));
        await Record(host, EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run1, wf, 1, """{"kind":"manual","payload":{}}""", "owner", WorkflowRunMode.Live), ct, "run1");
        await Record(host, EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run2, wf, 1, """{"kind":"manual","payload":{}}""", "owner", WorkflowRunMode.Live), ct, "run2");
        await Record(host, EventTypes.BoardBindingSettled, new BoardBindingSettled(BoardCardId.From(autoMoved), Moved: false, BoardAutoMoveReasons.MovedByPerson, "In Review", run2), ct, "auto");
        await ViewScenarios.CatchUp(host, ct);

        Assert.Equal(HttpStatusCode.OK, (await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{holder}}","kind":"run","reference":"{{run1.Value}}"}""", human))).Status);
        await ViewScenarios.CatchUp(host, ct);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{conflicted}}","kind":"run","reference":"{{run1.Value}}"}""", human))).Status);
        await ViewScenarios.CatchUp(host, ct);

        var read = await host.Http.Ask(Get($"/sindri/boards/{board}", human));
        Assert.Equal(HttpStatusCode.OK, read.Status);
        using var doc = JsonDocument.Parse(read.Body);
        var byId = doc.RootElement.GetProperty("board").GetProperty("cards").EnumerateArray().ToDictionary(static c => c.GetProperty("card").GetProperty("id").GetString()!, StringComparer.Ordinal);
        Assert.Equal(run1.Value, byId[holder].GetProperty("latestRun").GetProperty("runId").GetString());
        Assert.False(byId[conflicted].TryGetProperty("latestRun", out var cRun) && cRun.ValueKind != JsonValueKind.Null);
        Assert.False(byId[autoMoved].TryGetProperty("latestRun", out var aRun) && aRun.ValueKind != JsonValueKind.Null);
        Assert.Equal(("Idle", "Idle"), (byId[conflicted].GetProperty("status").GetProperty("word").GetString(), byId[autoMoved].GetProperty("status").GetProperty("word").GetString()));
    }

    [Theory(Timeout = 120_000), Trait("Lane", "integration")]
    [InlineData(false)]
    [InlineData(true)]   // a workflow step's agent ran and ended after the card's own
    public async Task The_shipped_board_route_says_an_agent_ended_when_the_cards_own_read_does(bool stepRanAfter)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var launch = LaunchId.From("LCH-" + new string('1', 32));
        var item = ItemId.From("ITM-" + new string('2', 32));
        var board = await Id(host, "/sindri/boards", """{"name":"Work"}""", "board", human, ct);
        var card = await Id(host, "/sindri/board-cards", $$"""{"board":"{{board}}","title":"Ship it"}""", "card", human, ct);
        var linked = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"session","reference":"claude-code/{{LaunchSessionName.For(launch)}}"}""", human));
        Assert.Equal(HttpStatusCode.OK, linked.Status);
        await Record(host, EventTypes.ItemOpenRequested, new ItemOpenRequested(launch, item, LaunchMode.Open, AgentId.From("claude-code"), "click"), ct);
        var started = new LaunchStarted(launch, item, LaunchMode.Open, AgentId.From("claude-code"), SessionId.From("conversation"), "tab",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:" + new string('a', 64));
        await Record(host, EventTypes.LaunchStarted, started, ct);
        await Record(host, EventTypes.SessionEnded, new SessionEnded(launch, SessionEndReason.Exit, 0), ct);
        if (stepRanAfter)
        {
            await ViewScenarios.CatchUp(host, ct);
            var step = LaunchId.From("LCH-" + new string('3', 32));
            var named = await host.Http.Ask(Post("/sindri/board-cards/link", $$"""{"card":"{{card}}","kind":"session","reference":"claude-code/{{LaunchSessionName.For(step)}}"}""", human));
            Assert.Equal(HttpStatusCode.OK, named.Status);
            await Record(host, EventTypes.LaunchStarted, started with { Launch = step, SessionId = SessionId.From("step-conversation"), Run = "build@1:1", Node = "build" }, ct, "step");
            await Record(host, EventTypes.SessionEnded, new SessionEnded(step, SessionEndReason.Exit, 0), ct, "step");
        }

        await ViewScenarios.CatchUp(host, ct);

        var read = await host.Http.Ask(Get($"/sindri/boards/{board}", human));
        var own = await host.Http.Ask(Get($"/sindri/boards/cards/{card}/agent", human));

        using var doc = JsonDocument.Parse(read.Body);
        Assert.True(doc.RootElement.GetProperty("board").GetProperty("cards")[0].GetProperty("agentEnded").GetBoolean());
        using var detail = JsonDocument.Parse(own.Body);
        var seat = detail.RootElement;
        Assert.Equal(("ended", true, launch.Value), (seat.GetProperty("state").GetString(), seat.GetProperty("resumable").GetBoolean(), seat.GetProperty("launch").GetString()));
    }

    private static async Task<string> Id(GoldenHost host, string path, string body, string of, (string Name, string Value)[] caller, CancellationToken ct)
    {
        var made = await host.Http.Ask(Post(path, body, caller));
        Assert.Equal(HttpStatusCode.OK, made.Status);
        await ViewScenarios.CatchUp(host, ct);
        using var doc = JsonDocument.Parse(made.Body);
        return doc.RootElement.GetProperty(of).GetProperty("id").GetString()!;
    }

    private static async Task Record<T>(GoldenHost host, string type, T payload, CancellationToken ct, string of = "own")
        where T : notnull
    {
        var services = host.App.Services;
        var entry = services.GetRequiredService<EventFactory>().Entry(type, payload, "started-agent-route:" + of + ":" + type);
        var appended = await services.GetRequiredService<ILedgerStore>().Append(entry, services.GetRequiredService<HeldLease>().Current!, ct);
        Assert.True(appended.IsSuccess, appended.IsError ? appended.Error.ToString() : null);
    }
}
