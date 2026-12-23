using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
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
        _tab = new UsageViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), _clock);
        _sindri.On("GET /sindri/home", """{"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[],"moving":[],"cursor":null,"degraded":[],"sources":[]}""");
    }

    public void Dispose() => _http.Dispose();

    private void Codex(string observedAt, string windows) =>
        _sindri.On(Route, $$$"""{"providers":[{"provider":"codex","state":"ok","observedAt":"{{{observedAt}}}","windows":[{{{windows}}}]},{"provider":"claude-code","state":"missing","observedAt":null,"windows":[]}]}""");

    private static string Window(string name, int used, string resets) => $$$"""{"name":"{{{name}}}","usedPct":{{{used}}},"resetsAt":"{{{resets}}}"}""";

    [Fact]
    public async Task A_fresh_figure_is_a_bar_per_window_with_times_in_the_phones_zone()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z") + "," + Window("weekly", 12, "2026-10-22T16:00:00Z"));

        await _tab.Load();

        var codex = _tab.Providers[0];
        Assert.Equal(("Codex", (string?)null, "as of 14:05", false), (codex.Name, codex.Unknown, codex.AsOf, codex.IsOld));
        Assert.Equal([new UsageBar("5h", 41, "41% used, resets today 4:00 PM"), new UsageBar("weekly", 12, "12% used, resets Thu 9:00 AM")], codex.Bars);
    }

    [Fact]
    public async Task A_provider_with_no_figure_says_so_and_draws_no_bar()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));

        await _tab.Load();

        var claude = _tab.Providers[1];
        Assert.Equal(("Claude", "Sindri doesn't know how much is left.", (string?)null), (claude.Name, claude.Unknown, claude.AsOf));
        Assert.Empty(claude.Bars);
    }

    [Theory]
    [InlineData("2026-10-19T20:41:00Z", false, "as of 13:41")]
    [InlineData("2026-10-19T20:39:00Z", true, "as of 13:39")]
    [InlineData("2026-10-18T21:05:00Z", true, "as of yesterday 14:05")]
    [InlineData("2026-10-17T21:05:00Z", true, "as of Oct 17 14:05")]
    public async Task A_figure_older_than_half_an_hour_is_old_and_always_says_from_when(string observed, bool old, string asOf)
    {
        Codex(observed, Window("weekly", 12, "2026-10-22T16:00:00Z"));

        await _tab.Load();

        Assert.Equal((old, asOf), (_tab.Providers[0].IsOld, _tab.Providers[0].AsOf));
    }

    [Fact]
    public async Task A_window_past_its_reset_has_no_bar_and_no_percentage()
    {
        Codex("2026-10-19T15:00:00Z", Window("5h", 97, "2026-10-19T16:00:00Z"));

        await _tab.Load();

        Assert.Equal([new UsageBar("5h", null, "Reset at 9:00 AM. Not read since.")], _tab.Providers[0].Bars);
    }

    [Fact]
    public async Task A_read_that_fails_keeps_the_last_bars_and_says_why()
    {
        Codex("2026-10-19T21:05:00Z", Window("5h", 41, "2026-10-19T23:00:00Z"));
        await _tab.Load();
        _sindri.Drop(Route);

        await _tab.Load();

        _ = Assert.Single(_tab.Providers[0].Bars);
        Assert.NotNull(_tab.Problem);
    }
}
