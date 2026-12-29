using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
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
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private bool _twentyFour;

    public UsageFlowTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new UsageViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), _clock, () => _twentyFour);
        _sindri.On("GET /sindri/sessions", """{"sessions":[],"recentlyEnded":[],"problems":[],"counts":{"live":0,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");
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
        "Stopped lanes come from an aw\u2011meta team. Sindri says: aw-meta is not on the PATH")]
    [InlineData(
        """{"name":"home-lanes","state":"not-set-up","lastGoodRead":null}""",
        "No agent team found",
        "Stopped lanes come from an aw\u2011meta team, and Sindri found none on this computer.")]
    [InlineData(
        """{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"aw-meta did not answer"}""",
        "Sindri can't see which lanes are stopped on this computer: aw-meta did not answer",
        "Just after Sindri starts, this comes by itself. If it stays, the read failed, and aw\u2011meta status on the computer says more.")]
    [InlineData(
        """{"name":"home-lanes","state":"paused","lastGoodRead":null,"reason":"paused by you"}""",
        "No word on stopped lanes: paused by you",
        "Sindri sent a state this app doesn't know. A newer app may say more.")]
    [InlineData(
        """{"name":"github","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}""",
        "Sindri can't see which lanes are stopped on this computer",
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
        Assert.Equal((null, null, "Sindri found no agent team on this computer, so the lanes may be old."), (_tab.Unseen, _tab.UnseenNext, _tab.Old));
        Assert.False(_tab.IsEmpty);
    }

    [Theory]
    [InlineData(
        """{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"not read yet since Sindri started"}""",
        "Sindri has no fresh read of the lanes, so these may be old: not read yet since Sindri started")]
    [InlineData(
        """{"name":"github","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}""",
        "Sindri doesn't say when the lanes were read, so they may be old.")]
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
    [InlineData("2026-01-01T09:30:00Z", "Lanes not read lately. This is from 11:30\u00a0AM.")]
    [InlineData("2025-12-31T09:30:00Z", "Lanes not read lately. This is from yesterday 11:30\u00a0AM.")]
    [InlineData("2025-12-29T09:30:00Z", "Lanes not read lately. This is from Dec 29, 2025 11:30\u00a0AM.")]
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
    public async Task Each_lane_out_of_usage_is_listed_with_Sindri_s_words_and_no_other_row_is()
    {
        Home(
            Row("lane:limited:api", "agent-limited", "api: stopped at its weekly limit, resets Dec 23 17:00 UTC"),
            Row("lane:recycle:ui", "lane-recycle", "ui: at 310k, recycle from a digest"));

        await _tab.Load();

        Assert.Equal(["api: stopped at its weekly limit, resets Dec 23 17:00 UTC"], _tab.Stops.Select(static s => s.Title), StringComparer.Ordinal);
        Assert.False(_tab.IsEmpty);
    }

    [Theory]
    [InlineData("2026-01-01T18:00:00Z", false, "Resets today at 8:00\u00a0PM")]
    [InlineData("2026-01-01T18:00:00Z", true, "Resets today at 20:00")]
    [InlineData("2026-01-02T18:00:00Z", true, "Resets tomorrow at 20:00")]
    [InlineData("2026-01-12T18:00:00Z", true, "Resets Jan 12 at 20:00")]
    [InlineData("2025-12-31T18:00:00Z", true, "Reset Dec 31, 2025 at 20:00. Not resumed yet.")]
    [InlineData("2026-01-01T09:50:00Z", false, "Reset at 11:50\u00a0AM. Not resumed yet.")]
    public async Task A_lanes_reset_is_said_in_the_phones_zone_and_clock(string resetsAt, bool twentyFour, string said)
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("phone", TimeSpan.FromHours(2), "phone", "phone"));
        _clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero));
        _twentyFour = twentyFour;
        Home(Row("lane:limited:api", "agent-limited", "api: stopped at its weekly limit")[..^1] + ",\"resetsAt\":\"" + resetsAt + "\"}");

        await _tab.Load();

        Assert.Equal([new UsageStop("api: stopped at its weekly limit") { Detail = said }], _tab.Stops);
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
    public async Task A_lost_link_takes_back_that_nobody_is_out_until_a_read_has_answered()
    {
        Home();
        await _tab.Load();

        ((IPhoneTab)_tab).LinkLost();
        Assert.False(_tab.IsEmpty);

        await _tab.Load();
        Assert.True(_tab.IsEmpty);
    }

    [Fact]
    public async Task A_drop_behind_another_tab_takes_back_that_nobody_is_out()
    {
        Home();
        await _tab.Load();
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            _ => [new PhonePage("Needs You", new Idle(), static () => new object()), new PhonePage("Usage", _tab, static () => new object())]);
        home.Follow(LinkState.Connected(7415));
        Assert.True(_tab.IsEmpty);

        home.Follow(LinkState.Idle);
        home.Follow(LinkState.Connected(7415));

        Assert.False(_tab.IsEmpty);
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
        Assert.Equal("Only the first five pages of Home were checked. More lanes may be out of usage.", _tab.Partial);
    }

    [Fact]
    public async Task Reading_the_tab_sends_nothing()
    {
        Home();

        await _tab.Load();

        Assert.All(_sindri.Calls, static c => Assert.StartsWith("GET ", c, StringComparison.Ordinal));
    }

    private sealed class Idle : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
