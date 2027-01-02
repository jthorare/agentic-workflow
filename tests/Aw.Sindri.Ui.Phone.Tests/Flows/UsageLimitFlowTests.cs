using System.Net;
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
public sealed class UsageLimitFlowTests : IDisposable
{
    private const string Route = "GET /sindri/usage-limits";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 10, 19, 21, 10, 0, TimeSpan.Zero));   // Monday 14:10 on the phone
    private readonly HttpClient _http;
    private readonly UsageViewModel _tab;

    public UsageLimitFlowTests()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("phone", TimeSpan.FromHours(-7), "phone", "phone"));
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new UsageViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), new PhoneClock(_clock, new FakePhoneSystem()), static (_, _) => { }, static () => { });
        _sindri.On("GET /sindri/home", """{"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[],"moving":[],"cursor":null,"degraded":[],"sources":[]}""");
    }

    public void Dispose() => _http.Dispose();

    private void Codex(string observedAt, string windows) =>
        _sindri.On(Route, $$$"""{"providers":[{"provider":"codex","state":"ok","observedAt":"{{{observedAt}}}","windows":[{{{windows}}}]},{"provider":"claude-code","state":"missing","observedAt":null,"windows":[]}]}""");

    private static string Window(string name, int used, string resets) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $$"""{"name":"{{name}}","usedPct":{{used}},"resetsAt":"{{resets}}"}""");

    [Fact]
    public async Task A_window_the_phone_does_not_know_keeps_its_name()
    {
        Codex("2026-10-19T21:05:00Z", Window("monthly", 41, "2026-10-19T23:00:00Z"));

        await _tab.Load();

        Assert.Equal("monthly", Assert.Single(_tab.Providers[0].Bars).Label);
    }

    [Fact]
    public async Task A_fresh_figure_is_a_bar_per_window_with_times_in_the_phones_zone()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z") + "," + Window("weekly", 12, "2026-10-22T16:00:00Z"));

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        var codex = _tab.Providers[0];
        Assert.Equal(("Codex", null, "as of 2:05\u00a0PM", false), (codex.Name, codex.Unknown, codex.AsOf, codex.IsOld));
        Assert.Equal([new UsageBar("5 hours", 41, "Resets today 4:00\u00a0PM"), new UsageBar("Week", 12, "Resets Thu 9:00\u00a0AM")], codex.Bars);
    }

    [Theory]
    [InlineData(74.4, "74%", nameof(PhoneTone.Primary))]
    [InlineData(74.5, "75%", nameof(PhoneTone.Warning))]
    [InlineData(89.4, "89%", nameof(PhoneTone.Warning))]
    [InlineData(89.5, "90%", nameof(PhoneTone.Error))]
    [InlineData(100, "100%", nameof(PhoneTone.Error))]
    public async Task A_share_changes_colour_at_the_percent_it_shows(double used, string share, string tone)
    {
        Codex("2026-10-19T21:05:00Z", string.Create(System.Globalization.CultureInfo.InvariantCulture, $$"""{"name":"5h","usedPct":{{used}},"resetsAt":null}"""));

        await _tab.Load();

        var bar = Assert.Single(_tab.Providers[0].Bars);
        Assert.Equal((share, tone), (bar.Share, bar.Tone.ToString()));
    }

    [Fact]
    public async Task A_provider_with_no_figure_says_what_its_sessions_do()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));
        _sindri.On("GET /sindri/sessions", SessionsJson.Of(SessionsJson.Row("s1", "running"), SessionsJson.Row("s2", "asking"), SessionsJson.Row("s3", "running"), SessionsJson.Row("x1", "running", provider: "codex")));

        await _tab.Load();

        Assert.Equal((null, "3 live sessions: 2 running, 1 waiting on you"), (_tab.Providers[0].Sessions, _tab.Providers[1].Sessions));
    }

    [Fact]
    public async Task A_provider_with_no_figure_and_no_session_says_that()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));
        _sindri.On("GET /sindri/sessions", SessionsJson.Of());

        await _tab.Load();

        Assert.Equal("No Claude sessions running.", _tab.Providers[1].Sessions);
    }

    [Fact]
    public async Task The_tab_says_when_it_was_last_read_and_a_failed_read_does_not_move_that()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));
        Assert.Null(_tab.Updated);
        await _tab.Load();
        Assert.Equal("Updated 2:10\u00a0PM", _tab.Updated);

        _clock.Advance(TimeSpan.FromMinutes(5));
        _sindri.Drop(Route);
        await _tab.Load();

        Assert.Equal("Updated 2:10\u00a0PM", _tab.Updated);
    }

    [Fact]
    public async Task A_provider_with_no_figure_says_so_and_draws_no_bar()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        var claude = _tab.Providers[1];
        Assert.Equal(("Claude", "No limit figure for Claude yet.", null), (claude.Name, claude.Unknown, claude.AsOf));
        Assert.Empty(claude.Bars);
    }

    [Theory]
    [InlineData("2026-10-19T20:41:00Z", false, "as of 1:41\u00a0PM")]
    [InlineData("2026-10-19T20:39:00Z", true, "as of 1:39\u00a0PM")]
    [InlineData("2026-10-18T21:05:00Z", true, "as of yesterday 2:05\u00a0PM")]
    [InlineData("2026-10-17T21:05:00Z", true, "as of Oct 17 2:05\u00a0PM")]
    public async Task A_figure_older_than_half_an_hour_is_old_and_always_says_from_when(string observed, bool old, string asOf)
    {
        Codex(observed, Window("weekly", 12, "2026-10-22T16:00:00Z"));

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Equal((old, asOf), (_tab.Providers[0].IsOld, _tab.Providers[0].AsOf));
    }

    [Fact]
    public async Task A_window_past_its_reset_has_no_bar_and_no_percentage()
    {
        Codex("2026-10-19T15:00:00Z", """{"name":"5h","usedPct":null,"resetsAt":"2026-10-19T16:00:00Z"}""");

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Equal([new UsageBar("5 hours", Used: null, "Reset at 9:00\u00a0AM. Not read since.")], _tab.Providers[0].Bars);
    }

    [Fact]
    public async Task A_share_read_before_the_window_started_over_draws_no_bar()
    {
        Codex("2026-10-19T15:00:00Z", Window("5h", 97, "2026-10-19T16:00:00Z"));

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Null(Assert.Single(_tab.Providers[0].Bars).Used);
    }

    [Fact]
    public async Task A_route_that_answers_an_error_says_so()
    {
        _sindri.On(Route, "{}", HttpStatusCode.InternalServerError);

        await _tab.Load();

        Assert.NotNull(_tab.Problem);
    }

    [Fact]
    public async Task A_read_that_fails_keeps_the_last_bars_and_says_why()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));
        await _tab.Load();
        _sindri.Drop(Route);

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        _ = Assert.Single(_tab.Providers[0].Bars);
        Assert.NotNull(_tab.Problem);
    }

    [Theory]
    [InlineData("null", "Reset time not known")]
    [InlineData("\"2026-10-20T16:00:00Z\"", "Resets tomorrow 9:00\u00a0AM")]
    [InlineData("\"2026-10-25T16:00:00Z\"", "Resets Sun 9:00\u00a0AM")]
    [InlineData("\"2026-10-26T16:00:00Z\"", "Resets Oct 26 9:00\u00a0AM")]
    public async Task A_reset_reads_by_how_far_away_it_is(string resets, string said)
    {
        Codex("2026-10-19T21:05:00Z", $$$"""{"name":"weekly","usedPct":41,"resetsAt":{{{resets}}}}""");

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Equal(said, Assert.Single(_tab.Providers[0].Bars).Text);
    }

    [Fact]
    public async Task A_reset_that_passed_on_an_earlier_day_says_which_day()
    {
        Codex("2026-10-18T15:00:00Z", """{"name":"5h","usedPct":null,"resetsAt":"2026-10-18T16:00:00Z"}""");

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Equal("Reset Oct 18 at 9:00\u00a0AM. Not read since.", Assert.Single(_tab.Providers[0].Bars).Text);
    }

    [Fact]
    public async Task A_figure_with_no_time_is_old_and_says_the_time_is_not_known()
    {
        _sindri.On(Route, """{"providers":[{"provider":"codex","state":"ok","observedAt":null,"windows":[{"name":"5h","usedPct":4,"resetsAt":null}]}]}""");

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Equal((true, "time not known"), (_tab.Providers[0].IsOld, _tab.Providers[0].AsOf));
    }

    [Fact]
    public async Task A_provider_whose_figure_cant_be_read_is_not_known()
    {
        _sindri.On(Route, """{"providers":[{"provider":"codex","state":"unreadable","observedAt":null,"windows":[]}]}""");

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Equal(["No limit figure for Codex yet.", "No limit figure for Claude yet."], _tab.Providers.Select(static p => p.Unknown), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_Sindri_with_no_such_route_is_not_known_and_not_an_error()
    {
        _sindri.On(Route, "{}", HttpStatusCode.NotFound);

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.Null(_tab.Problem);
        Assert.All(_tab.Providers, static p => Assert.NotNull(p.Unknown));
    }

    [Fact]
    public async Task Limits_that_fail_on_the_first_read_say_why_and_leave_who_is_out_read()
    {
        await _tab.Load();

        Assert.Empty(_tab.Providers);
        Assert.NotNull(_tab.Problem);
        Assert.NotNull(_tab.Unseen);
    }

    [Fact]
    public async Task A_computer_Sindri_cannot_see_says_so_once()
    {
        _sindri.On(Route, """{"providers":[{"provider":"codex","state":"missing","observedAt":null,"windows":[]}]}""");

        await _tab.Load();

        Assert.NotNull(_tab.Unseen);
        Assert.False(_tab.ShowsProviders);
    }

    [Fact]
    public async Task A_figure_still_shows_on_a_computer_whose_lanes_cant_be_seen()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));

        await _tab.Load();

        Assert.True(_tab.ShowsProviders);
    }

    [Fact]
    public async Task The_bars_still_come_when_Home_cant_be_read()
    {
        _sindri.Drop("GET /sindri/home");
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));

        await _tab.Load();

        Assert.Equal(2, _tab.Providers.Count);
        Assert.NotNull(_tab.Problem);
    }
}
