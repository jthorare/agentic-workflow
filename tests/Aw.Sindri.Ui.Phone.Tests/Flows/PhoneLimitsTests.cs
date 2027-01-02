using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>How long the phone waits for a computer that says nothing, what it shows while the views lag, and what Usage asks at once.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneLimitsTests : IDisposable
{
    private const string Home = "GET /sindri/home";
    private const string Limits = "GET /sindri/usage-limits";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public PhoneLimitsTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        Waits.Decisions(_sindri, risky: false, "DEC-1");
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task A_page_that_gets_no_answer_says_so_after_fifteen_seconds_and_can_be_read_again()
    {
        _ = _sindri.Hold(Waits.Rows);
        var tab = new NeedsYouViewModel(_api, Address, new FakeAppLock(), _clock);
        var reading = tab.Reload.Run();
        _clock.Advance(TimeSpan.FromSeconds(14));
        Assert.False(tab.Reload.CanExecute(parameter: null));

        _clock.Advance(TimeSpan.FromSeconds(1));
        await reading.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.NotNull(tab.Problem);
        Assert.True(tab.Reload.CanExecute(parameter: null));
    }

    [Fact]
    public async Task A_call_that_changes_something_gets_thirty_seconds()
    {
        _ = _sindri.Hold(Waits.Answer("DEC-1"));
        var sending = _api.Decide(Address(), "DEC-1", new DecideRequest("accept", Note: null), TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromSeconds(29));
        Assert.False(sending.IsCompleted);

        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.True(SindriUiErrors.IsDeadline((await sending).Error));
    }

    [Fact]
    public async Task Views_that_lag_give_what_there_is_and_no_error()
    {
        _ = _sindri.Behind.Add(Waits.Rows);
        _api.WaitFor(8);

        var read = await _api.NeedsYouIfChanged(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(1, read.Value.AsOf.Cursor);
        Assert.Equal([Waits.Rows, Waits.Rows], _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_unchanged_list_reaches_the_event_only_when_the_views_did()
    {
        _sindri.Tags[Waits.Rows] = "\"same\"";
        _ = await _api.NeedsYouIfChanged(Address(), TestContext.Current.CancellationToken);
        _ = _sindri.Behind.Add(Waits.Rows);
        _api.WaitFor(8);
        Assert.Equal(1, (await _api.NeedsYouIfChanged(Address(), TestContext.Current.CancellationToken)).Value.AsOf.Cursor);

        _sindri.Behind.Clear();
        _api.WaitFor(8);
        Assert.Equal(8, (await _api.NeedsYouIfChanged(Address(), TestContext.Current.CancellationToken)).Value.AsOf.Cursor);
    }

    [Fact]
    public async Task Usage_asks_for_the_limits_the_agents_and_the_sessions_at_once_and_shows_the_figures_first()
    {
        _sindri.On(Limits, """{"providers":[{"provider":"codex","state":"ok","observedAt":null,"windows":[{"name":"5h","usedPct":4,"resetsAt":null}]}]}""");
        _sindri.On(Home, """
            {"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},
            "counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[],"moving":[],"cursor":null,"degraded":[],"sources":[]}
            """);
        var (limits, home) = (_sindri.Hold(Limits), _sindri.Hold(Home));
        var tab = new UsageViewModel(_api, Address, _clock, static (_, _) => { }, static () => { });

        var loading = tab.Load();

        Assert.Equal([Home, "GET /sindri/sessions", Limits], _sindri.Calls.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.PropertyChanged += (_, _) =>
        {
            if (tab.ShowsProviders)
            {
                _ = shown.TrySetResult();
            }
        };
        limits.SetResult();
        await shown.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(loading.IsCompleted);
        home.SetResult();
        await loading;
        Assert.Null(tab.Problem);
    }

    private static Uri Address() => RemoteSindri.Address(5000);
}
