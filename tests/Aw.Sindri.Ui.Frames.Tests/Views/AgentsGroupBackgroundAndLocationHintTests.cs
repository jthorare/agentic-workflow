using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>The location explanation is visible once on the group band, alongside any known terminal (#2811).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsGroupBackgroundAndLocationHintTests : FrameHost
{
    [Theory]
    [InlineData(1000, false)]
    [InlineData(1000, true)]
    [InlineData(1728, false)]
    [InlineData(1728, true)]
    public Task The_band_differs_from_rows_and_explains_missing_locations(int width, bool mixed) => OnUi(async () =>
    {
        Server.SessionAnswer = Pair(mixed);
        var (window, shell) = await Connected(width: width, height: 1000);
        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Groups.Count > 0);
        Settle(window);

        var group = window.GetVisualDescendants().OfType<SessionGroup>().Single();
        var header = Named<Button>(group, "AgentGroupToggle");
        var hint = Named<TextBlock>(header, "SessionLocationHint");
        Assert.True(hint.IsEffectivelyVisible && hint.Bounds.Width > 0 && hint.Bounds.Height > 0);
        Assert.Equal(mixed ? "1 location unavailable" : "Session locations unavailable", hint.Text);
        var band = Assert.IsType<ISolidColorBrush>(header.Background, exactMatch: false);
        Assert.True(band.Opacity > 0 && band.Color.A > 0);
        var rows = group.GetVisualDescendants().OfType<SessionRow>().ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.NotEqual(band.Color, (Named<Border>(row, "SessionRowFrame").Background as ISolidColorBrush)?.Color));
        var locations = rows.SelectMany(row => Named<Border>(row, "SessionRowWhere").GetVisualDescendants()
            .OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text)).ToList();
        Assert.Equal(mixed ? "Warp" : string.Empty, string.Join(',', locations));
    });

    private static RouteAnswer Pair(bool mixed)
    {
        var answer = RouteAnswer.Api("sessions", "fixture-three-providers");
        var body = JsonNode.Parse(answer.Body)!; // why: fixture contains three sessions
        var sessions = body["sessions"]!.AsArray(); // why: guaranteed by the fixture
        var unknown = sessions[2]!; // why: the third session has an unknown host
        var known = sessions[1]!; // why: the second session has a Warp host
        unknown["launchId"] = null;
        unknown["launch"] = null;
        unknown["state"] = "asking";
        known["asking"] = null;
        known["state"] = "asking";
        if (!mixed)
        {
            known["host"] = unknown["host"]?.DeepClone();
        }

        sessions.RemoveAt(0);
        return answer with { Body = body.ToJsonString() };
    }
}
