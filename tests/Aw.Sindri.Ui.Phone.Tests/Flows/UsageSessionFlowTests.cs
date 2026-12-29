using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The Usage tab lists the sessions Sindri started that stopped on a limit (issue 5953).</summary>
[Trait("Lane", "unit")]
public sealed class UsageSessionFlowTests : IDisposable
{
    private const string Route = "GET /sindri/sessions";
    private const string Lanes = """{"name":"home-lanes","state":"ok","lastGoodRead":"2026-10-19T21:00:00Z"}""";
    private const string NoTeam = """{"name":"home-lanes","state":"not-set-up","lastGoodRead":null}""";
    private const string LaneRow = """{"id":"lane-1","version":1,"kind":"agent-limited","group":"needs-you","title":"api is out of usage","facts":[],"waitsOn":"you","since":"2026-10-19T20:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"lanes","readAt":"2026-10-19T21:00:00Z","connection":null}}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 10, 19, 21, 10, 0, TimeSpan.Zero));   // Monday 14:10 on the phone
    private readonly HttpClient _http;
    private readonly UsageViewModel _tab;

    public UsageSessionFlowTests()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("phone", TimeSpan.FromHours(-7), "phone", "phone"));
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new UsageViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), _clock);
        Home(Lanes);
        Sessions();
    }

    public void Dispose() => _http.Dispose();

    private void Home(string source, string rows = "") => _sindri.On(
        "GET /sindri/home",
        $$$"""{"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[{{{rows}}}],"moving":[],"cursor":null,"degraded":[],"sources":[{{{source}}}]}""");

    private void Sessions(params string[] rows) => _sindri.On(
        Route,
        $$$"""{"sessions":[{{{string.Join(',', rows)}}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-10-19T21:10:00Z"}""");

    private static string Session(string provider, string label, string? title, string? limitedSince, bool own = true) =>
        $$$"""{"ref":"{{{provider}}}/abc","provider":"{{{provider}}}","providerLabel":"{{{label}}}","id":"abc","idKnown":true,"state":"idle","asking":null,"stateSource":"hook","estimated":false,"repo":"shop","worktree":".claude/worktrees/export","host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-10-19T20:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":{{{(title is null ? "null" : "\"" + title + "\"")}}},"pid":null{{{(limitedSince is null ? string.Empty : ",\"limitedSince\":\"" + limitedSince + "\"" + (own ? ",\"limitOnOwnAccount\":true" : string.Empty))}}}}""";

    private void CodexLeft(string observedAt) => _sindri.On(
        "GET /sindri/usage-limits",
        $$$"""{"providers":[{"provider":"codex","state":"ok","observedAt":"{{{observedAt}}}","windows":[{"name":"weekly","usedPct":40,"resetsAt":"2026-10-22T16:00:00Z"},{"name":"5h","usedPct":100,"resetsAt":"2026-10-19T23:00:00Z"}]}]}""");

    [Fact]
    public async Task A_stopped_session_is_listed_with_since_when_and_what_is_left_of_its_fullest_window()
    {
        CodexLeft("2026-10-19T21:05:00Z");
        Sessions(Session("codex", "Codex", "Retry the export", "2026-10-19T21:05:00Z"), Session("claude-code", "Claude Code", "Busy one", limitedSince: null));

        await _tab.Load();

        Assert.Equal(
            [new UsageStop("Retry the export: Codex stopped at its usage limit") { Detail = "Since 2:05\u00a0PM. 5 hours: 100% used, resets today at 4:00\u00a0PM" }],
            _tab.Stops);
        Assert.False(_tab.IsEmpty);
        Assert.Null(_tab.Problem);
    }

    [Fact]
    public async Task With_no_figure_and_no_title_it_names_the_place_and_since_when()
    {
        Sessions(Session("claude-code", "Claude Code", title: null, "2026-10-18T21:05:00Z"));

        await _tab.Load();

        Assert.Equal([new UsageStop("shop, export: Claude Code stopped at its usage limit") { Detail = "Since yesterday 2:05\u00a0PM" }], _tab.Stops);
    }

    [Fact]
    public async Task An_old_figure_says_from_when_it_is()
    {
        CodexLeft("2026-10-19T19:00:00Z");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        Assert.EndsWith("resets today at 4:00\u00a0PM (as of 12:00\u00a0PM)", Assert.Single(_tab.Stops).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_window_that_started_over_since_the_stop_is_said_and_not_the_next_windows_reset()
    {
        _sindri.On(
            "GET /sindri/usage-limits",
            """{"providers":[{"provider":"codex","state":"ok","observedAt":"2026-10-19T21:05:00Z","windows":[{"name":"weekly","usedPct":40,"resetsAt":"2026-10-22T16:00:00Z"},{"name":"5h","usedPct":null,"resetsAt":"2026-10-19T21:08:00Z"}]}]}""");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        Assert.Equal("Since 2:05\u00a0PM. 5 hours: Reset at 2:08\u00a0PM. Not read since.", Assert.Single(_tab.Stops).Detail);
    }

    [Fact]
    public async Task A_window_that_is_still_full_is_said_over_one_that_started_over()
    {
        _sindri.On(
            "GET /sindri/usage-limits",
            """{"providers":[{"provider":"codex","state":"ok","observedAt":"2026-10-19T21:05:00Z","windows":[{"name":"weekly","usedPct":100,"resetsAt":"2026-10-22T16:00:00Z"},{"name":"5h","usedPct":null,"resetsAt":"2026-10-19T21:08:00Z"}]}]}""");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        Assert.Equal("Since 2:05\u00a0PM. Week: 100% used, resets Thu at 9:00\u00a0AM", Assert.Single(_tab.Stops).Detail);
    }

    [Fact]
    public async Task A_figure_read_after_the_stop_with_no_full_window_says_usage_is_left_and_names_no_reset()
    {
        _sindri.On(
            "GET /sindri/usage-limits",
            """{"providers":[{"provider":"codex","state":"ok","observedAt":"2026-10-19T21:08:00Z","windows":[{"name":"weekly","usedPct":40,"resetsAt":"2026-10-22T16:00:00Z"},{"name":"5h","usedPct":3,"resetsAt":"2026-10-20T02:08:00Z"}]}]}""");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        Assert.Equal("Since 2:05\u00a0PM. There is usage left again", Assert.Single(_tab.Stops).Detail);
    }

    [Fact]
    public async Task A_session_of_another_sign_in_gets_no_figure_of_the_owners()
    {
        CodexLeft("2026-10-19T21:05:00Z");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z", own: false));

        await _tab.Load();

        Assert.Equal("Since 2:05\u00a0PM", Assert.Single(_tab.Stops).Detail);
    }

    [Fact]
    public async Task With_no_team_a_stopped_session_is_listed_under_no_headline_about_teams()
    {
        Home(NoTeam);
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.Equal((null, null, null), (_tab.Unseen, _tab.UnseenNext, _tab.Old));
    }

    [Fact]
    public async Task A_session_read_that_fails_keeps_what_was_read_and_does_not_say_nobody_is_out()
    {
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));
        await _tab.Load();
        _sindri.Drop(Route);

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.NotNull(_tab.Problem);
        Sessions();
        await _tab.Load();
        Assert.True(_tab.IsEmpty);
    }

    [Fact]
    public async Task A_Sindri_with_no_session_list_is_no_error()
    {
        _sindri.On(Route, "{}", HttpStatusCode.NotFound);

        await _tab.Load();

        Assert.Null(_tab.Problem);
        Assert.Empty(_tab.Stops);
    }

    [Fact]
    public async Task With_Home_unread_a_stopped_session_still_shows_under_the_error()
    {
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));
        _sindri.Drop("GET /sindri/home");

        await _tab.Load();

        Assert.Equal("Retry: Codex stopped at its usage limit", Assert.Single(_tab.Stops).Title);
        Assert.NotNull(_tab.Problem);
        Assert.False(_tab.IsEmpty);
    }

    [Fact]
    public async Task A_Home_read_that_fails_keeps_the_lanes_read_before_beside_the_sessions_read_now()
    {
        Home(Lanes, LaneRow);
        await _tab.Load();
        _sindri.Drop("GET /sindri/home");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        Assert.Equal(["Retry: Codex stopped at its usage limit", "api is out of usage"], _tab.Stops.Select(static s => s.Title), StringComparer.Ordinal);
        Assert.Equal("Home couldn't be read, so the lanes may be old.", _tab.Old);
    }

    [Fact]
    public async Task With_Home_unread_no_headline_about_teams_stands_over_a_stopped_session()
    {
        Home(NoTeam);
        await _tab.Load();
        Assert.NotNull(_tab.Unseen);
        _sindri.Drop("GET /sindri/home");
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.Equal((null, null, null), (_tab.Unseen, _tab.UnseenNext, _tab.Old));
    }

    [Fact]
    public async Task A_stopped_session_is_listed_before_Home_has_answered()
    {
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));
        var held = _sindri.Hold("GET /sindri/home");

        var load = _tab.Load();
        await Until(() => _tab.Stops.Count > 0);

        Assert.Equal("Retry: Codex stopped at its usage limit", Assert.Single(_tab.Stops).Title);
        Assert.True(_tab.IsLoading);
        Assert.True(_tab.ShowsProviders);
        held.SetResult();
        await load;
        Assert.False(_tab.IsLoading);
        _ = Assert.Single(_tab.Stops);
    }

    [Fact]
    public async Task A_session_that_stopped_since_shows_over_the_lanes_read_before_while_Home_is_read_again()
    {
        Home(Lanes, LaneRow);
        await _tab.Load();
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));
        var held = _sindri.Hold("GET /sindri/home");

        var load = _tab.Load();
        await Until(() => _tab.Stops.Count > 1);

        Assert.Equal(["Retry: Codex stopped at its usage limit", "api is out of usage"], _tab.Stops.Select(static s => s.Title), StringComparer.Ordinal);
        held.SetResult();
        await load;
    }

    [Fact]
    public async Task Nobody_is_out_goes_when_a_stopped_session_is_listed_before_Home_answers()
    {
        await _tab.Load();
        Assert.True(_tab.IsEmpty);
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));
        var held = _sindri.Hold("GET /sindri/home");

        var load = _tab.Load();
        await Until(() => _tab.Stops.Count > 0);

        _ = Assert.Single(_tab.Stops);
        Assert.False(_tab.IsEmpty);
        held.SetResult();
        await load;
    }

    [Fact]
    public async Task No_headline_about_teams_stands_over_a_session_listed_before_Home_answers()
    {
        Home(NoTeam);
        await _tab.Load();
        Assert.NotNull(_tab.Unseen);
        Sessions(Session("codex", "Codex", "Retry", "2026-10-19T21:05:00Z"));
        var held = _sindri.Hold("GET /sindri/home");

        var load = _tab.Load();
        await Until(() => _tab.Stops.Count > 0);

        _ = Assert.Single(_tab.Stops);
        Assert.Equal((null, null), (_tab.Unseen, _tab.UnseenNext));
        held.SetResult();
        await load;
    }

    // why: gives up after about a second, so the assert that follows says what is missing
    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; i < 1000 && !there(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }
}
