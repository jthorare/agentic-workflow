using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Node;

/// <summary>A refused link launch on the node panel offers "Try again", which repeats the same link (#3060).</summary>
[Lane(TestLane.Unit)]
public sealed class NodePanelLaunchTests
{
    private const string Node = "feature:tabs.tab-manager";
    private const string Link = "https://github.com/x/y/blob/main/src/a/File17.ts";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

#pragma warning disable MA0136 // a raw string with line ends is the readable form of this JSON
    private static readonly string _served = $$"""
        {
          "mapVersion": "v1",
          "node": { "key": "{{Node}}", "kind": "file", "label": "File17", "provenance": "human", "confirmed": true, "trust": "trusted", "confidence": 1, "source": { "kind": "file", "ref": "src/a/File17.ts", "url": "{{Link}}" } },
          "aliases": [],
          "out": [],
          "in": []
        }
        """.ReplaceLineEndings("\n");
#pragma warning restore MA0136

    private static async Task<(NodePanelViewModel Panel, FakeLauncher Launcher)> Open()
    {
        var api = new FakeSindriApi { NodeAnswer = new RouteAnswer(HttpStatusCode.OK, _served) };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var catalog = new CatalogViewModel(clipboard, clock);
        var url = new Uri("http://127.0.0.1:1/");
        catalog.Show(url, api, (await api.Commands(url, Token)).Value);
        var launcher = new FakeLauncher();
        var page = new ContextPageViewModel(new ContextPorts(api, () => url, clipboard, clock, catalog, _ => { }, launcher));
        await page.Opened(Token);
        var rect = page.Whole.Geometry!.Nodes.First(n => n.Key == Node).Rect;
        page.Whole.PointerClicked(rect.CenterX, rect.CenterY);
        await page.Whole.Panel.Reading;
        return (page.Whole.Panel, launcher);
    }

    [Fact]
    public async Task Launch_retry_repeats_the_last_link()
    {
        var (panel, launcher) = await Open();
        launcher.Refuse = true;
        await panel.OpenLink(Token);
        Assert.True(panel.LaunchFailed);
        Assert.True(panel.CanRetryLaunch);

        launcher.Refuse = false;
        await panel.RetryLaunch(Token);

        Assert.Equal([Link], launcher.Opened);
        Assert.False(panel.LaunchFailed);
        Assert.False(panel.CanRetryLaunch);
    }

    [Fact]
    public async Task Try_again_is_hidden_before_any_launch_fails()
    {
        var (panel, _) = await Open();

        Assert.False(panel.CanRetryLaunch);
    }
}
