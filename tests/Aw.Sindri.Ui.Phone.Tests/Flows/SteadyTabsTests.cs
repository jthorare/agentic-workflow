using System.Globalization;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The bar's tabs are made once: a read or a tap changes what they say, not which objects they are.</summary>
[Trait("Lane", "unit")]
public sealed class SteadyTabsTests : IDisposable
{
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _needs;
    private readonly HomeViewModel _home;
    private readonly List<string?> _told = [];

    public SteadyTabsTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var computer = new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), computer.Id, clock);
        _needs = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        _home = new HomeViewModel(computer, static () => Task.CompletedTask, static () => { }, _ =>
        [
            new PhonePage("Boards", new PendingTab(), static () => new object()) { Id = PhoneTabId.Boards },
            new PhonePage("Needs You", _needs, static () => new object()) { Id = PhoneTabId.NeedsYou },
            new PhonePage("Usage", new PendingTab(), static () => new object()) { Id = PhoneTabId.Usage },
        ]);
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task The_same_answer_again_makes_no_tab_and_tells_no_badge()
    {
        Waiting(2);
        await _needs.Load();
        var tabs = _home.Tabs.ToArray();
        _needs.PropertyChanged += (_, e) => _told.Add(e.PropertyName);
        _home.PropertyChanged += (_, e) => _told.Add(e.PropertyName);

        await _needs.Load();

        Assert.Equal(tabs, _home.Tabs, ReferenceEqualityComparer.Instance);
        Assert.Equal("2", _home.Tabs[1].Badge);
        Assert.DoesNotContain(nameof(NeedsYouViewModel.Badge), _told, StringComparer.Ordinal);
        Assert.DoesNotContain(nameof(HomeViewModel.Tabs), _told, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Another_count_is_told_once_and_shows_on_the_same_tab()
    {
        Waiting(1);
        await _needs.Load();
        var tab = _home.Tabs[1];
        _needs.PropertyChanged += (_, e) => _told.Add(e.PropertyName);

        Waiting(3);
        await _needs.Load();

        Assert.Same(tab, _home.Tabs[1]);
        Assert.Equal("3", tab.Badge);
        _ = Assert.Single(_told, static name => string.Equals(name, nameof(NeedsYouViewModel.Badge), StringComparison.Ordinal));
    }

    [Fact]
    public void A_tap_on_a_tab_keeps_the_tabs_and_their_commands()
    {
        var (tabs, taps) = (_home.Tabs.ToArray(), _home.Tabs.Select(static t => t.Open).ToArray());

        tabs[1].Open.Execute(parameter: null);

        Assert.Equal("Needs You", _home.Tab);
        Assert.Equal(tabs, _home.Tabs, ReferenceEqualityComparer.Instance);
        Assert.Equal(taps, _home.Tabs.Select(static t => t.Open), ReferenceEqualityComparer.Instance);
        Assert.Equal([false, true], _home.Tabs.Select(static t => t.IsOn));
    }

    [Fact]
    public void Opening_the_phone_adds_the_other_tabs_and_keeps_the_ones_that_showed()
    {
        var closed = _home.Tabs.ToArray();

        _home.IsWide = true;

        Assert.Equal(["Boards", "Needs You", "Usage"], _home.Tabs.Select(static t => t.Label), StringComparer.Ordinal);
        Assert.Equal(closed, _home.Tabs.Take(2), ReferenceEqualityComparer.Instance);
        _home.IsWide = false;
        Assert.Equal(closed, _home.Tabs, ReferenceEqualityComparer.Instance);
    }

    private void Waiting(int count) => _sindri.On(
        "GET /sindri/needs-you",
        $$"""{"rows":[{{string.Join(',', Enumerable.Range(0, count).Select(Row))}}],"empty":null,"asOf":{{AsOf}}}""");

    private static string Row(int n) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""{"id":"question:release@3:{{n}}:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Question {{n}}","reason":"asks","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x","takesText":true,"choices":[]}""");
}
