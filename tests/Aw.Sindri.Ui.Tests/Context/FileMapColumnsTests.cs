using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>The Files view's columns (#3675): a cell with nothing to say is empty, and a column empty in every row is not drawn.</summary>
[Lane(TestLane.Unit)]
public sealed class FileMapColumnsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FileMapViewModel Files(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    [Fact]
    public async Task A_file_with_no_feature_and_no_ticket_has_empty_cells()
    {
        var files = Files(new FakeSindriApi());
        await files.Load("src/tabs/", Token);

        var pinned = Assert.Single(files.Rows, r => string.Equals(r.Name, "Pinned.ts", StringComparison.Ordinal));

        Assert.Equal((string.Empty, string.Empty), (pinned.ForText, pinned.IntentText));
    }

    [Fact]
    public async Task A_column_with_something_in_a_row_is_kept_and_the_layout_gives_it_width()
    {
        var files = Files(new FakeSindriApi());
        await files.Load("src/tabs/", Token);

        Assert.True(files.HasForColumn);
        Assert.True(files.HasIntentColumn);
        Assert.Equal("2*,3*,2*,2*", files.ColumnLayout);
    }

    [Fact]
    public async Task A_column_empty_in_every_row_has_no_width()
    {
        var api = new FakeSindriApi
        {
            FileMapResponder = _ =>
            {
                var body = GoldenFiles.Node("context-filemap", "src-tabs");
                foreach (var entry in body["entries"]!.AsArray())
                {
                    entry!["features"] = new System.Text.Json.Nodes.JsonArray();
                    entry["intent"] = null;
                }

                return new RouteAnswer(System.Net.HttpStatusCode.OK, body.ToJsonString());
            },
        };
        var files = Files(api);

        await files.Load("src/tabs/", Token);

        Assert.False(files.HasForColumn);
        Assert.False(files.HasIntentColumn);
        Assert.Equal("2*,0,0,2*", files.ColumnLayout);
    }
}
