using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.CodeIndex;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

public sealed partial class GoldenContractTests
{
    [Fact]
    public void The_services_goldens_carry_why_a_service_is_paused_or_failed_and_what_it_does()
    {
        var paused = Read<ServiceList>("services", "paused").Services!.Single(s => string.Equals(s.Name, "heartbeat", StringComparison.Ordinal));
        var failed = Read<ServiceList>("services", "ran-failed").Services!.Single(s => string.Equals(s.Name, "heartbeat", StringComparison.Ordinal));

        Assert.Equal(("Records that Sindri is alive.", "human:cli", DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture)),
            (paused.Description, paused.PausedBy, paused.PausedAt));
        Assert.Equal(("failed", "SND-SCHED-001", null), (failed.LastRun!.Outcome, failed.LastRun.Code, failed.LastRun.Detail));
    }

    [Fact]
    public void The_status_goldens_carry_every_field_the_health_page_reads()
    {
        // The one running scenario keeps its pre-#2258 name 'running-unapproved'; with no approval its profile is just the live file.
        var running = Read<StatusView>("status", "running-unapproved");

        Assert.Equal((true, 4242, 1L, 1), (running.Running, running.Pid, running.Epoch, running.ApiVersion));
        _ = Assert.NotNull(running.LeaseExpiresAt);
        Assert.NotNull(running.Profile.Live);
        Assert.Null(running.Profile.Problem);
        Assert.EndsWith("profile.yaml", running.Profile.Source, StringComparison.Ordinal);
        Assert.Equal(("heartbeat", "5s"), (running.Services[0].Name, running.Services[0].Every));
        Assert.Equal("healthy", running.Health?.Word);
    }

    [Fact]
    public void The_self_heal_status_golden_carries_the_count_the_newest_time_and_the_folder()
    {
        var drafts = Read<StatusView>("status", "self-heal-drafts").SelfHeal;

        Assert.Equal((2, DateTimeOffset.Parse("2026-01-02T03:04:05Z", CultureInfo.InvariantCulture), false), (drafts!.Count, drafts.NewestAt, drafts.Unreadable));
        Assert.EndsWith("/self-heal/drafts", drafts.Folder, StringComparison.Ordinal);
        Assert.Null(Read<StatusView>("status", "running-unapproved").SelfHeal);
    }

    [Fact]
    public void The_code_index_status_golden_carries_each_repos_health()
    {
        var status = Read<CodeIndexStatusView>("code-index-status", "all-repos");

        var health = status.Health ?? [];
        Assert.NotEmpty(health);
        Assert.Equal(status.Repos.Select(r => r.Repo), health.Select(h => h.Repo), StringComparer.Ordinal);
        Assert.All(health, h => Assert.Equal(("ok", null, null), (h.State, h.EmbeddingsPercent, h.Waiting)));
    }

    [Fact]
    public void The_ping_and_event_goldens_carry_the_fields_the_follower_reads()
    {
        var ping = Read<PingView>("ping", "running");
        var started = Read<EventView>("events", "process-started");

        Assert.Equal((4242, 1L), (ping.Pid, ping.Epoch));
        Assert.Equal((1L, "process.started"), (started.Sequence, started.Type));
    }

    [Fact]
    public void The_reviews_fix_golden_carries_the_file_error_the_fix_sheet_shows()
    {
        var sent = Read<ReviewFixSent>("reviews-fix", "file-not-written");

        Assert.Equal(("waiting", null), (sent.Went, sent.Session));
        Assert.StartsWith("The fix-task file wasn't written", sent.FileError, StringComparison.Ordinal);
    }

    // FakeSindriHandler writes the 2xx bodies by hand so it can serve any model state; it must write Sindri's shape.
    [Fact]
    public void The_fake_handler_writes_the_goldens_status_ping_and_event_shapes()
    {
        foreach (var scenario in (string[])["running-unapproved", "self-heal-drafts"])
        {
            var golden = GoldenFiles.Api("status", scenario);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(golden), JsonNode.Parse(FakeSindriHandler.Status(Read<StatusView>("status", scenario)))), scenario);
        }

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(GoldenFiles.Api("ping", "running")), JsonNode.Parse(FakeSindriHandler.Ping(Read<PingView>("ping", "running")))));
        var goldenEvent = JsonNode.Parse(GoldenFiles.Api("events", "process-started"))!.AsObject(); // why: the golden is a JSON object
        var fakeEvent = JsonNode.Parse(FakeSindriHandler.Event(Read<EventView>("events", "process-started")))!.AsObject(); // why: as above
        Assert.Equal(goldenEvent.Select(p => p.Key), fakeEvent.Select(p => p.Key), StringComparer.Ordinal);
    }

    // F13 (test-1): the four spec-shaped status goldens (P2's, until P2 writes its own) say what the pill and the follower read.
    [Theory]
    [InlineData("running-healthy", "healthy", 41L, 41L, false, false, null, null, 0)]
    [InlineData("running-degraded", "degraded", 41L, 41L, false, false, null, null, 1)]
    [InlineData("running-rebuilding", "rebuilding", 12L, 42L, true, false, null, null, 0)]
    [InlineData("running-stalled", "stalled", 41L, 42L, false, true, 42L, "service.ran", 1)]
    public void The_spec_shaped_status_goldens_are_read_in_full(string scenario, string word, long cursor, long head, bool rebuilding, bool stalled, long? stalledAt, string? stalledType, int problems)
    {
        var status = AwJson.Deserialize<StatusView>(Encoding.UTF8.GetBytes(GoldenFiles.UiScenarios("status", scenario)), SindriApiClient.Json).Value;

        Assert.Equal(1, status.ApiVersion);
        Assert.Equal((word, problems), (status.Health!.Word, status.Health.Problems.Count));
        Assert.Equal((cursor, head, rebuilding, stalled, stalledAt, stalledType), (status.Views!.Cursor, status.Views.LedgerHead, status.Views.Rebuilding, status.Views.Stalled, status.Views.StalledAt, status.Views.StalledType));
        _ = Assert.NotNull(status.Views.ProjectedAt);
    }

    // F13: the handler writes the spec-shaped status goldens exactly, stalledAt and stalledType included.
    [Theory]
    [InlineData("running-healthy")]
    [InlineData("running-degraded")]
    [InlineData("running-rebuilding")]
    [InlineData("running-stalled")]
    public void The_fake_handler_writes_the_spec_shaped_status_goldens(string scenario)
    {
        var golden = GoldenFiles.UiScenarios("status", scenario);
        var status = AwJson.Deserialize<StatusView>(Encoding.UTF8.GetBytes(golden), SindriApiClient.Json).Value;

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(golden), JsonNode.Parse(FakeSindriHandler.Status(status))), scenario);
    }

    // A stale token: Sindri's human-stale-token golden as served, the token read again and the call retried once.
    [Fact]
    public async Task The_stale_token_golden_is_retried_once_with_the_token_read_again()
    {
        var handler = new FakeSindriHandler(new FakeSindriApi()) { RequiredToken = "fresh-start-token" };
        var token = new InMemoryHumanToken();
        token.Then("stale-start-token", "fresh-start-token");

        var status = await new SindriApiClient(new HttpClient(handler), token, TimeProvider.System).Status(_api, Token);

        Assert.True(status.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);
    }

    // Refused after the retry: the golden's code and its detail as served (the sentence is the golden's, never a copy:
    // SND-AUTH-001's text changes in API P2 unit F), with no third call.
    [Theory]
    [InlineData("stale-start-token", "human-stale-token")]
    [InlineData(null, "human-no-token")]
    public async Task A_refusal_golden_after_the_retry_is_its_code_and_detail(string? held, string scenario)
    {
        var handler = new FakeSindriHandler(new FakeSindriApi()) { RequiredToken = "fresh-start-token" };
        var golden = Read<ProblemView>("status", scenario);

        var status = await new SindriApiClient(new HttpClient(handler), new InMemoryHumanToken(held), TimeProvider.System).Status(_api, Token);

        Assert.Equal(("SND-AUTH-001", ErrorKind.Forbidden, golden.Detail), (status.Error.Code, status.Error.Kind, status.Error.Message));
        Assert.Equal(["/sindri/status", "/sindri/status"], handler.Requests.Select(r => r.Path), StringComparer.Ordinal);
    }

    [Fact]
    public void The_p1_catalog_carries_every_field_the_control_renderer_reads()
    {
        var catalog = AwJson.Deserialize<CommandList>(Encoding.UTF8.GetBytes(GoldenFiles.Api("commands", "catalog")), SindriApiClient.Json).Value;

        var rebuild = Assert.Single(catalog.Rows, r => r.Action == "RebuildViews");
        Assert.Equal(("desk", "ready", "sindri views rebuild", false, false), (rebuild.Class, rebuild.Ui, rebuild.Cli, rebuild.Destructive, rebuild.ReadsViews));
        var stop = Assert.Single(catalog.Rows, r => r.Action == "StopProcess");
        Assert.Equal(("ready", true), (stop.Ui, stop.Destructive));
    }

    [Fact]
    public void The_relink_failed_pins_golden_reads_every_field_of_moved_and_a_pin_without_it_has_none()
    {
        var pins = Read<PinsView>("context-pins", "moved-relink-failed");

        var moved = Assert.IsType<PinMovedView>(pins.Pins[0].Moved);
        Assert.Equal(("v0", "v1", 2, 3, null, true), (moved.FromVersion, moved.ToVersion, moved.Gained, moved.Lost, moved.RecordsLinked, moved.RelinkFailed));
        Assert.Equal([("auth", "Sign in", 2), (null, null, 1)], [.. moved.To.Select(t => (t.Id, t.Name, t.Features))]);
        Assert.Null(pins.Pins[1].Moved);
        Assert.All(Read<PinsView>("context-pins", "approved").Pins, p => Assert.Null(p.Moved));
    }

    // Every optional field is asserted by value: a renamed one would still read, as null.
    [Fact]
    public void The_worktrees_golden_carries_the_cap_and_each_rows_size_pr_state_and_session()
    {
        var list = Read<Ui.Aw.Sindri.Contracts.Worktrees.WorktreeList>("worktrees", "listed");

        Assert.Equal(64, list.Cap);
        Assert.Equal(["wt_00000000000a", "wt_00000000000b", null], list.Worktrees.Select(static w => w.WorktreeId), StringComparer.Ordinal);
        Assert.Equal([true, true, false], list.Worktrees.Select(static w => w.Tracked));
        Assert.Equal((long?[])[4_294_967_296L, null, null], list.Worktrees.Select(static w => w.DiskBytes));
        Assert.Equal(["open", null, null], list.Worktrees.Select(static w => w.PrState), StringComparer.Ordinal);
        Assert.Equal(["claude-code/s-1", null, null], list.Worktrees.Select(static w => w.Session), StringComparer.Ordinal);
    }

    // why: State is a string in the app, so a renamed state word still reads; the words are pinned here
    [Fact]
    public void The_usage_limits_goldens_carry_every_field_and_state_word_the_phone_reads()
    {
        static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, CultureInfo.InvariantCulture);

        var figure = Assert.Single(Read<UsageLimitsView>("usage-limits", "figure").Providers);
        Assert.Equal(("codex", "ok", At("2025-12-31T23:50:00Z")), (figure.Provider, figure.State, figure.ObservedAt));
        Assert.Equal([new UsageWindowView("5h", UsedPct: null, At("2025-12-31T23:00:00Z")), new UsageWindowView("weekly", 12.5, At("2026-01-04T00:00:00Z"))], figure.Windows);

        foreach (var state in (string[])["missing", "unreadable"])
        {
            var none = Assert.Single(Read<UsageLimitsView>("usage-limits", state).Providers);
            Assert.Equal(("codex", state, null), (none.Provider, none.State, none.ObservedAt));
            Assert.Empty(none.Windows);
        }
    }

    [Fact]
    public void The_agent_choices_golden_carries_what_the_model_picker_shows()
    {
        var agents = Read<AgentChoicesView>("agent-choices", "listed").Agents;
        Assert.NotNull(agents);

        Assert.Equal(["antigravity", "claude-code", "codex", "cursor"], agents.Select(static a => a.Id), StringComparer.Ordinal);
        Assert.Equal(["Antigravity", "Claude Code", "Codex", "Cursor"], agents.Select(static a => a.Name), StringComparer.Ordinal);
        Assert.Equal((false, "not signed in"), (agents[0].CanStart, agents[0].Why));
        Assert.Equal([new AgentChoiceModelView("haiku", "Haiku"), new AgentChoiceModelView("opus", "Opus")], agents[1].Models);
        Assert.Equal("its model list could not be read", agents[2].ModelsProblem);
    }

    // A refusal's ProblemDetails names its SND code in title; any other body has none.
    private static T Read<T>(string slug, string scenario)
        where T : class =>
        AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(GoldenFiles.Api(slug, scenario)), SindriApiClient.Json).Value;

    // A view's own "title" (an instance's, a child's) is no refusal: ProblemDetails also carries a numeric status.
    private static ProblemView? Problem(byte[] body)
    {
        if (JsonNode.Parse(body) is not JsonObject { } json || json["status"] is not JsonValue { } || json["traceId"] is null)
        {
            return null;
        }

        var problem = AwJson.Deserialize<ProblemView>(body, SindriApiClient.Json);
        return problem is { IsSuccess: true, Value.Title.Length: > 0 } ? problem.Value : null;
    }

    /// <summary>An event golden: one event (S1's), or the data of each frame a stream scenario sent, as an array (API P5).</summary>
    // One slug for GET and POST /requests (U3-API-5): the list-* scenarios are RequestList, the others RequestFiled.
    private static Result<object> AsRequests(byte[] body) =>
        JsonNode.Parse(body) is JsonObject node && node.ContainsKey("requests") ? As<RequestList>(body) : As<RequestFiledView>(body);

    // One slug for GET and POST /context/map/review: the post-* scenarios are the decision's reply, the others the queue.
    private static Result<object> AsReview(byte[] body) =>
        JsonNode.Parse(body) is JsonObject node && node.ContainsKey("result") ? As<ReviewDecisionResponse>(body) : As<ReviewQueueView>(body);

    private static Result<object> AsEvents(byte[] body)
    {
        var node = JsonNode.Parse(body);
        if (node is not JsonArray frames)
        {
            return As<EventView>(body);
        }

        foreach (var frame in frames)
        {
            var read = As<EventView>(Encoding.UTF8.GetBytes(frame?.ToJsonString() ?? "null"));
            if (read.IsError)
            {
                return read;
            }
        }

        return frames;
    }

    // GET /todos/{id}'s shape: { asOf, todo }; the todo is read as the app reads one from the list.
    private static Result<object> AsShownTodo(byte[] body)
    {
        var todo = (JsonNode.Parse(body) as JsonObject)?["todo"];
        return todo is null ? new Error("TEST-001", ErrorKind.Invalid, "no todo in the answer") : As<TodoView>(Encoding.UTF8.GetBytes(todo.ToJsonString()));
    }

    private static Result<object> AsJsonObject(byte[] body) =>
        JsonNode.Parse(body) is JsonObject node ? node : new Error("TEST-001", ErrorKind.Invalid, "the answer is not a JSON object");

    private static Result<object> As<T>(byte[] body)
        where T : class
    {
        var value = AwJson.Deserialize<T>(body, SindriApiClient.Json);
        return value.IsSuccess ? value.Value : value.Error;
    }
}
