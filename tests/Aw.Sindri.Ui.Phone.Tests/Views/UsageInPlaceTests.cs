using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A read of the Usage tab keeps the cards that are there: a card is what VoiceOver stands on and a finger touches for as long as it is the same control.</summary>
[Trait("Lane", "integration")]
public sealed class UsageInPlaceTests : IDisposable
{
    private const string LimitsRoute = "GET /sindri/usage-limits";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly UsageViewModel _tab;

    public UsageInPlaceTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        _http = new HttpClient(_sindri);
        _tab = new UsageViewModel(
            RemoteSindri.Client(_http, secrets, ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch)),
            static () => RemoteSindri.Address(5000),
            new FakeTimeProvider(KnownInstants.Epoch));
        Sessions();
        Limits(4);
        Lanes("api", "web");
    }

    public void Dispose() => _http.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_read_without_a_change_builds_nothing_and_lays_nothing_out(bool sessionsFail) => OnView(async window =>
    {
        if (sessionsFail)
        {
            _sindri.On("GET /sindri/sessions", "{}", System.Net.HttpStatusCode.InternalServerError);
            await Read(window);
        }

        var before = window.GetVisualDescendants().ToHashSet();
        var passes = 0;
        window.LayoutUpdated += (_, _) => passes++;

        await ReadAndRunJobs();

        Assert.Equal((0, 0), (window.GetVisualDescendants().Count(v => !before.Contains(v)), passes));

        // why: the 0 above says something only if a change is counted by the same read
        Limits(5);
        await ReadAndRunJobs();

        Assert.NotEqual(0, passes);
    });

    [Fact]
    public Task A_new_figure_is_drawn_on_the_cards_that_are_there() => OnView(async window =>
    {
        var before = window.GetVisualDescendants().ToHashSet();

        Limits(5);
        await Read(window);

        Assert.Equal(0, window.GetVisualDescendants().Count(v => !before.Contains(v)));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.Text?.StartsWith("5% used", StringComparison.Ordinal) == true);
    });

    [Fact]
    public Task A_read_problem_changes_to_another_one_and_clears() => OnView(async window =>
    {
        var alarm = window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("alarm"));
        _sindri.Drop(LimitsRoute);
        await Read(window);
        var dropped = _tab.Problem;

        _sindri.On(LimitsRoute, "{}", System.Net.HttpStatusCode.InternalServerError);
        await Read(window);

        Assert.NotNull(dropped);
        Assert.NotEqual(dropped, _tab.Problem);
        Assert.Contains(alarm.GetVisualDescendants().OfType<TextBlock>(), t => string.Equals(t.Text, _tab.Problem, StringComparison.Ordinal));

        Limits(4);
        await Read(window);

        Assert.Null(_tab.Problem);
        Assert.DoesNotContain("shown", alarm.Classes, StringComparer.Ordinal);
    });

    [Fact]
    public Task A_kept_card_says_the_new_time_of_its_figure_and_is_no_longer_old() => OnView(async window =>
    {
        var card = window.GetVisualDescendants().OfType<Border>().First(static b => b.Classes.Contains("phone-card") && b.DataContext is UsageProvider);
        var codex = _tab.Providers[0];
        Assert.Contains("old", card.Classes, StringComparer.Ordinal);

        Limits(4, "\"2026-01-01T00:00:00Z\"");
        await Read(window);

        Assert.Same(codex, card.DataContext);
        Assert.False(codex.IsOld);
        Assert.DoesNotContain("old", card.Classes, StringComparer.Ordinal);
        Assert.StartsWith("as of ", codex.AsOf, StringComparison.Ordinal);
        Assert.Contains(card.GetVisualDescendants().OfType<TextBlock>(), t => string.Equals(t.Text, codex.AsOf, StringComparison.Ordinal));
    });

    [Fact]
    public async Task A_stop_that_comes_and_one_that_goes_keep_the_other_cards_in_the_read_order()
    {
        await _tab.Load();
        var web = _tab.StopCards[1];
        var providers = _tab.Providers.ToList();

        Lanes("new", "web");
        await _tab.Load();

        Assert.Same(web, _tab.StopCards[1]);
        Assert.Equal(["new: stopped", "web: stopped"], _tab.Stops.Select(static s => s.Title), StringComparer.Ordinal);
        Assert.Equal(providers, _tab.Providers);
    }

    private void Sessions() => _sindri.On("GET /sindri/sessions", """{"sessions":[],"recentlyEnded":[],"problems":[],"counts":{"live":0,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");

    private void Limits(int used, string observedAt = "null") => _sindri.On(
        LimitsRoute,
        $$$"""{"providers":[{"provider":"codex","state":"ok","observedAt":{{{observedAt}}},"windows":[{"name":"5h","usedPct":{{{used}}},"resetsAt":null}]}]}""");

    private void Lanes(params string[] names) => _sindri.On(
        "GET /sindri/home",
        $$$"""{"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false},"counts":{"needsYou":0,"moving":0,"snoozed":0,"done":0},"needsYou":[{{{string.Join(',', names.Select(Row))}}}],"moving":[],"cursor":null,"degraded":[],"sources":[{"name":"home-lanes","state":"ok","lastGoodRead":"2026-01-01T09:30:00Z"}]}""");

    private static string Row(string name) =>
        $$$"""{"id":"lane:limited:{{{name}}}","version":1,"kind":"agent-limited","group":"needs-you","title":"{{{name}}}: stopped","facts":[],"waitsOn":"you","since":"2026-01-01T00:00:00Z","rank":{"blocks":0,"weight":1,"sinceRank":1,"position":1},"blocksList":[],"links":[],"state":"open","snoozeUntil":null,"doneAt":null,"actions":["open-session"],"source":{"name":"lanes","readAt":"2026-01-01T00:00:00Z","connection":null}}""";

    private async Task Read(Window window)
    {
        await ReadAndRunJobs();
        window.UpdateLayout();
    }

    // why: UpdateLayout raises LayoutUpdated even with nothing to lay out, so a counted read asks for no layout of its own
    private async Task ReadAndRunJobs()
    {
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();
    }

    private Task<bool> OnView(Func<Window, Task> act) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(UsageInPlaceTests).Assembly).Dispatch(async () =>
        {
            var window = new Window { Width = 381, Height = 678, Content = new UsageView { DataContext = _tab } };
            window.Show();
            try
            {
                await Read(window);
                await act(window);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
