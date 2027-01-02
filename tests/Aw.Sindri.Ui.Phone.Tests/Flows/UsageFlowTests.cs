using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class UsageFlowTests : IDisposable
{
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly UsageViewModel _tab;
    private readonly List<(string Title, WallTarget Session)> _opened = [];
    private int _walls;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public UsageFlowTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new UsageViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), new PhoneClock(_clock, new FakePhoneSystem()), (title, target) => _opened.Add((title, target)), () => _walls++);
    }

    public void Dispose() => _http.Dispose();

    private static string Row(string id, string kind, string title) =>
        $$$"""{"id":"{{{id}}}","version":1,"kind":"{{{kind}}}","group":"needs-you","title":"{{{title}}}","facts":[],"waitsOn":"you","since":"2026-01-01T00:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"lanes","readAt":"2026-01-01T00:00:00Z","connection":null}}""";

    private void Home(params string[] rows) => HomeFrom("""{"name":"home-lanes","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}""", rows);

    private void HomeFrom(string source, params string[] rows) =>
        _sindri.On("GET /sindri/home", $$$"""{"asOf":{{{AsOf}}},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[{{{string.Join(',', rows)}}}],"moving":[],"cursor":null,"degraded":[],"sources":[{{{source}}}]}""");

    private const string NoTeam = """{"name":"home-lanes","state":"not-set-up","lastGoodRead":null,"reason":"aw-meta is not on the PATH"}""";

    [Theory]
    [InlineData(
        NoTeam,
        "No agent team found",
        "The list of stopped agents comes from an aw\u2011meta team. Sindri says: aw-meta is not on the PATH")]
    [InlineData(
        """{"name":"home-lanes","state":"not-set-up","lastGoodRead":null}""",
        "No agent team found",
        "The list of stopped agents comes from an aw\u2011meta team, and Sindri found none on this computer.")]
    [InlineData(
        """{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"aw-meta did not answer"}""",
        "Sindri can't see which agents are stopped on this computer: aw-meta did not answer",
        "Just after Sindri starts, this comes by itself. If it stays, the read failed, and aw\u2011meta status on the computer says more.")]
    [InlineData(
        """{"name":"home-lanes","state":"paused","lastGoodRead":null,"reason":"paused by you"}""",
        "No word on stopped agents: paused by you",
        "Sindri sent a state this app doesn't know. A newer app may say more.")]
    [InlineData(
        """{"name":"github","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}""",
        "Sindri can't see which agents are stopped on this computer",
        "The Sindri on it doesn't send this. Updating Sindri there may add it.")]
    public async Task A_computer_Sindri_cannot_see_usage_on_says_why_and_not_that_nobody_is_out(string source, string said, string next)
    {
        HomeFrom(source);

        await _tab.Load();

        Assert.False(_tab.IsEmpty);
        Assert.Equal((said, next), (_tab.Unseen, _tab.UnseenNext));
    }

    [Fact]
    public async Task With_no_team_found_the_providers_figures_stay()
    {
        _sindri.On("GET /sindri/usage-limits", """{"providers":[{"provider":"codex","state":"ok","observedAt":null,"windows":[{"name":"5h","usedPct":4,"resetsAt":null}]}]}""");
        HomeFrom(NoTeam);

        await _tab.Load();

        Assert.True(_tab.ShowsProviders);
        Assert.Equal("No agent team found", _tab.Unseen);
        _ = Assert.Single(_tab.Providers[0].Bars);
    }

    [Fact]
    public async Task Rows_kept_with_no_team_found_are_said_to_be_old_under_no_headline()
    {
        HomeFrom(NoTeam, Row("lane:limited:api", "agent-limited", "api: stopped"));

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.Equal((null, null, "Sindri found no agent team on this computer, so these may be old."), (_tab.Unseen, _tab.UnseenNext, _tab.Old));
        Assert.False(_tab.IsEmpty);
    }

    [Theory]
    [InlineData(
        """{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"not read yet since Sindri started"}""",
        "Sindri has no fresh read of the agents, so these may be old: not read yet since Sindri started")]
    [InlineData(
        """{"name":"github","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}""",
        "Sindri doesn't say when these were read, so they may be old.")]
    public async Task Rows_without_a_current_read_are_said_to_be_old_under_no_headline(string source, string said)
    {
        HomeFrom(source, Row("lane:limited:api", "agent-limited", "api: stopped"));

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.Equal((null, null, said), (_tab.Unseen, _tab.UnseenNext, _tab.Old));
        Assert.False(_tab.IsEmpty);
    }

    [Fact]
    public async Task A_stale_read_keeps_its_rows_and_says_from_when_they_are()
    {
        HomeFrom("""{"name":"home-lanes","state":"stale","lastGoodRead":"2026-01-01T09:30:00Z","reason":"not read in the last 5 minutes"}""", Row("lane:limited:api", "agent-limited", "api: stopped"));

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.False(_tab.IsEmpty);
    }

    [Theory]
    [InlineData("2026-01-01T09:30:00Z", "Not read lately. This is from 11:30\u00a0AM.")]
    [InlineData("2025-12-31T09:30:00Z", "Not read lately. This is from yesterday 11:30\u00a0AM.")]
    [InlineData("2025-12-29T09:30:00Z", "Not read lately. This is from Dec 29, 2025 11:30\u00a0AM.")]
    public async Task A_stale_read_is_dated_in_the_phones_zone_as_the_bars_are(string read, string said)
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("phone", TimeSpan.FromHours(2), "phone", "phone"));
        _clock.Advance(TimeSpan.FromHours(10));
        HomeFrom($$"""{"name":"home-lanes","state":"stale","lastGoodRead":"{{read}}"}""");

        await _tab.Load();

        Assert.Equal(said, _tab.Old);
    }

    [Fact]
    public async Task A_stale_read_with_no_row_does_not_say_nobody_is_out()
    {
        HomeFrom("""{"name":"home-lanes","state":"stale","lastGoodRead":"2026-01-01T09:30:00Z"}""");

        await _tab.Load();

        Assert.False(_tab.IsEmpty);
        Assert.NotNull(_tab.Old);
    }

    [Fact]
    public async Task Each_lane_out_of_usage_is_listed_and_no_other_row_is()
    {
        Home(
            Row("lane:limited:api", "agent-limited", "api: stopped at its weekly limit, resets Dec 23 17:00 UTC"),
            Row("lane:recycle:ui", "lane-recycle", "ui: at 310k, recycle from a digest"));

        await _tab.Load();

        var stop = Assert.Single(_tab.Stops);
        Assert.Equal(("api", "Stopped at its weekly limit, reset Dec\u00a023,\u00a02025\u00a05:00\u00a0PM"), (stop.Name, stop.Line));
        Assert.False(_tab.IsEmpty);
    }

    [Theory]
    [InlineData("resets Jan 1 17:00 UTC", "resets today\u00a010:00\u00a0AM")]
    [InlineData("resets Jan 2 05:30 UTC", "resets today\u00a010:30\u00a0PM")]
    [InlineData("resets Jan 3 17:00 UTC", "resets Sat\u00a010:00\u00a0AM")]
    [InlineData("resets Dec 31 17:00 UTC", "reset yesterday\u00a010:00\u00a0AM")]
    [InlineData("reset time unknown", "reset time unknown")]
    [InlineData("stopped since Jan 1 07:30 UTC", "stopped since 12:30\u00a0AM")]
    public async Task Every_time_of_a_stopped_agent_is_in_the_phones_zone(string sent, string said)
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("phone", TimeSpan.FromHours(-7), "phone", "phone"));
        _clock.Advance(TimeSpan.FromHours(8));   // 1:00 on Thursday, January 1, on the phone
        Home(Row("lane:limited:api", "agent-limited", "api: stopped at its weekly limit, " + sent));

        await _tab.Load();

        var line = Assert.Single(_tab.Stops).Line;
        Assert.Equal("Stopped at its weekly limit, " + said, line);
        Assert.DoesNotContain("UTC", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tap_on_a_stopped_agent_opens_its_own_session()
    {
        Home(Row("lane:limited:api", "agent-limited", "api: stopped at its usage limit, reset time unknown"));
        _sindri.On("GET /sindri/sessions", SessionsJson.Of(SessionsJson.Row("s1", "running", "ui"), SessionsJson.Row("s2", "idle", "api")));

        await _tab.Load();
        var stop = Assert.Single(_tab.Stops);
        await stop.Open.Run();

        Assert.Equal(new WallTarget("claude-code", "s2"), stop.Session);
        Assert.Equal([("api", new WallTarget("claude-code", "s2"))], _opened);
        Assert.Equal(0, _walls);
    }

    [Fact]
    public async Task In_the_app_a_tap_puts_the_agents_page_over_the_tabs_and_else_brings_up_the_Wall()
    {
        Home(Row("lane:limited:api", "agent-limited", "api: stopped at its usage limit, reset time unknown"), Row("lane:limited:ui", "agent-limited", "ui: stopped at its usage limit, reset time unknown"));
        _sindri.On("GET /sindri/sessions", SessionsJson.Of(SessionsJson.Row("s2", "idle", "api")));
        var shown = new List<PhonePage>();
        var selected = new List<PhoneTabId>();
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
        var context = new PhoneTabContext(computer, RemoteSindri.Client(_http, secrets, computer.Id, _clock), static () => RemoteSindri.Address(5000), new FakeAppLock(), secrets, _clock, shown.Add) { Select = selected.Add };
        var tab = Assert.IsType<UsageViewModel>(Ui.Phone.Views.PhoneTabs.All.Single(static k => k.Id == PhoneTabId.Usage).Page(context).Model);

        await tab.Load();
        await tab.Stops[0].Open.Run();
        await tab.Stops[1].Open.Run();

        Assert.Equal("api", Assert.Single(shown).Label);
        Assert.Equal([PhoneTabId.Wall], selected);
    }

    [Theory]
    [InlineData]
    [InlineData("s1", "s2")]
    public async Task A_stopped_agent_with_no_session_that_is_surely_its_own_opens_the_Wall(params string[] found)
    {
        Home(Row("lane:limited:api", "agent-limited", "api: stopped at its usage limit, reset time unknown"));
        _sindri.On("GET /sindri/sessions", SessionsJson.Of([.. found.Select(static id => SessionsJson.Row(id, "idle", "api"))]));

        await _tab.Load();
        var stop = Assert.Single(_tab.Stops);
        await stop.Open.Run();

        Assert.Null(stop.Session);
        Assert.Empty(_opened);
        Assert.Equal(1, _walls);
    }

    [Fact]
    public async Task With_no_lane_out_it_says_so_only_after_a_read()
    {
        Assert.False(_tab.IsEmpty);
        Home();

        await _tab.Load();

        Assert.True(_tab.IsEmpty);
    }

    [Fact]
    public async Task A_read_that_fails_keeps_what_was_read_and_says_why()
    {
        Home(Row("lane:limited:api", "agent-limited", "api: stopped at its usage limit, reset time unknown"));
        await _tab.Load();
        _sindri.Drop("GET /sindri/home");

        await _tab.Load();

        _ = Assert.Single(_tab.Stops);
        Assert.NotNull(_tab.Problem);
    }

    [Fact]
    public async Task A_failed_lane_read_clears_a_previous_empty_message_until_recovery()
    {
        Home();
        await _tab.Load();
        HomeFrom("""{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"no answer"}""");

        await _tab.Load();

        Assert.False(_tab.IsEmpty);
        Assert.Contains("no answer", _tab.Unseen, StringComparison.Ordinal);

        Home();
        await _tab.Load();

        Assert.True(_tab.IsEmpty);
        Assert.Null(_tab.Unseen);
    }

    [Fact]
    public async Task A_call_that_fails_takes_back_that_nobody_is_out()
    {
        Home();
        await _tab.Load();
        _sindri.Drop("GET /sindri/home");

        await _tab.Load();

        Assert.False(_tab.IsEmpty);
        Assert.NotNull(_tab.Problem);
    }

    [Fact]
    public async Task A_cursor_after_five_pages_means_incomplete_and_never_empty()
    {
        _sindri.On("GET /sindri/home", $$$"""{"asOf":{{{AsOf}}},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[],"moving":[],"cursor":"next","degraded":[],"sources":[{"name":"home-lanes","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}]}""");

        await _tab.Load();

        Assert.Equal(5, _sindri.Calls.Count(static c => string.Equals(c, "GET /sindri/home", StringComparison.Ordinal)));
        Assert.False(_tab.IsEmpty);
        Assert.Equal("Only the first five pages of Home were checked. More agents may be out of usage.", _tab.Partial);
    }

    [Fact]
    public async Task Reading_the_tab_sends_nothing()
    {
        Home();

        await _tab.Load();

        Assert.All(_sindri.Calls, static c => Assert.StartsWith("GET ", c, StringComparison.Ordinal));
    }
}
