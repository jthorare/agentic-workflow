using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>The map status says the live map was built under older map rules (rulesOlder, #1125): the Context page says so beside its head, in plain words, and stays quiet when the field is false or absent (#1153).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextRulesOlderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Uri _url = new("http://127.0.0.1:1/");

    private static RouteAnswer Status(bool? rulesOlder)
    {
        var status = JsonNode.Parse(GoldenFiles.Api("context-map", "map-tabs-anchor"))!.AsObject();   // why: the golden is a JSON object
        if (rulesOlder is { } value)
        {
            status["rulesOlder"] = value;
        }

        return new RouteAnswer(HttpStatusCode.OK, status.ToJsonString());
    }

    private static async Task<ContextPageViewModel> Shown(RouteAnswer status, bool withRefreshRow = true, List<string>? changed = null)
    {
        var api = new FakeSindriApi { MapStatusAnswer = status };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var catalog = new CatalogViewModel(clipboard, clock);
        if (withRefreshRow)
        {
            catalog.Show(_url, api, (await api.Commands(_url, Token)).Value);
        }

        var follows = new List<Func<Uri, CancellationToken, Task>>();
        var page = new ContextPageViewModel(new ContextPorts(api, () => _url, clipboard, clock, catalog, follows.Add));
        if (changed is not null)
        {
            page.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
        }

        await page.Opened(Token);
        foreach (var follow in follows)
        {
            await follow(_url, Token);
        }

        return page;
    }

    [Fact]
    public async Task A_map_built_under_older_rules_says_so_in_the_CLI_words()
    {
        var page = await Shown(Status(rulesOlder: true));

        Assert.Equal((true, "This map was built under older rules. Press Refresh map to rebuild it."), (page.ShowRulesOlder, page.RulesOlderText));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task A_status_without_older_rules_stays_quiet(bool? rulesOlder)
    {
        var page = await Shown(Status(rulesOlder));

        Assert.False(page.ShowRulesOlder);
    }

    [Fact]
    public async Task Older_rules_line_has_no_command_text()
    {
        var page = await Shown(Status(rulesOlder: true));

        Assert.DoesNotContain("sindri ", page.RulesOlderText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Older_rules_line_is_hidden_without_a_refresh_control()
    {
        var page = await Shown(Status(rulesOlder: true), withRefreshRow: false);

        Assert.Null(page.RefreshControl);
        Assert.False(page.ShowRulesOlder);
    }

    // The view binds the button's DataContext to RefreshControl: without its own change the binding stays null and the button draws blank, every state at once (frame for #4839).
    [Fact]
    public async Task Refresh_control_announces_itself_when_the_older_rules_line_shows()
    {
        var changed = new List<string>();
        var page = await Shown(Status(rulesOlder: true), changed: changed);

        Assert.NotNull(page.RefreshControl);
        Assert.Contains(nameof(ContextPageViewModel.RefreshControl), changed, StringComparer.Ordinal);
    }
}
