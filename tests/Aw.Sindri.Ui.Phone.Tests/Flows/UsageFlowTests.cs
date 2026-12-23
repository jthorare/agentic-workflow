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
public sealed class UsageFlowTests : IDisposable
{
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly UsageViewModel _tab;

    public UsageFlowTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new UsageViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000));
    }

    public void Dispose() => _http.Dispose();

    private static string Row(string id, string kind, string title) =>
        $$$"""{"id":"{{{id}}}","version":1,"kind":"{{{kind}}}","group":"needs-you","title":"{{{title}}}","facts":[],"waitsOn":"you","since":"2026-01-01T00:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"lanes","readAt":"2026-01-01T00:00:00Z","connection":null}}""";

    private void Home(params string[] rows) => Page(rows);

    private void Page(string[] rows, string cursor = "null", string sources = "[]") =>
        _sindri.On("GET /sindri/home", $$$"""{"asOf":{{{AsOf}}},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[{{{string.Join(',', rows)}}}],"moving":[],"cursor":{{{cursor}}},"degraded":[],"sources":{{{sources}}}}""");

    [Fact]
    public async Task A_failed_lane_read_clears_a_previous_empty_message_until_recovery()
    {
        Home();
        await _tab.Load();
        Page([], sources: """[{"name":"home-lanes","state":"unavailable","lastGoodRead":null,"reason":"no answer"}]""");

        await _tab.Load();

        Assert.False(_tab.IsEmpty);
        Assert.Contains("no answer", _tab.Problem, StringComparison.Ordinal);

        Home();
        await _tab.Load();

        Assert.True(_tab.IsEmpty);
        Assert.Null(_tab.Problem);
    }

    [Fact]
    public async Task A_cursor_after_five_pages_means_incomplete_and_never_empty()
    {
        Page([], cursor: "\"next\"");

        await _tab.Load();

        Assert.Equal(5, _sindri.Calls.Count);
        Assert.False(_tab.IsEmpty);
        Assert.NotNull(_tab.Problem);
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
    public async Task Reading_the_tab_sends_nothing()
    {
        Home();

        await _tab.Load();

        Assert.All(_sindri.Calls, static c => Assert.StartsWith("GET ", c, StringComparison.Ordinal));
    }
}
