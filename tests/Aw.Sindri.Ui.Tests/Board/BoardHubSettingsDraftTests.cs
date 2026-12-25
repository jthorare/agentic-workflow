using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue #6105: a re-read of the board keeps what a person is typing in Board Settings.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubSettingsDraftTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> InSettings()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        await hub.OpenSettingsAsync(Token);
        return hub;
    }

    private async Task ReadAChangedCard(BoardHubViewModel hub)
    {
        _server.SeedBoards(BoardSamples.Typical with { Cards = [BoardSamples.Card("crd_1", "In Progress", "Another title"), BoardSamples.Typical.Cards![1]] });
        await hub.Refresh(_url, Token);
    }

    [Fact]
    public async Task A_changed_card_keeps_an_unsaved_rename_and_a_new_column()
    {
        var hub = await InSettings();
        hub.EditableColumns.Single(static c => string.Equals(c.Name, "In Progress", StringComparison.Ordinal)).Name = "Building";
        hub.NewColumnName = "QA";
        hub.AddDraftColumn();
        string[] drafted = [.. hub.EditableColumns.Select(static c => c.Name)];

        await ReadAChangedCard(hub);

        Assert.Equal(drafted, hub.EditableColumns.Select(static c => c.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Picking_an_icon_keeps_the_unsaved_columns()
    {
        var hub = await InSettings();
        hub.NewColumnName = "QA";
        hub.AddDraftColumn();

        await hub.SetIconAsync("🚀", Token);

        Assert.Contains("QA", hub.EditableColumns.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.Equal("🚀", hub.DraftIcon);
    }

    [Fact]
    public async Task Untouched_fields_follow_columns_changed_elsewhere()
    {
        var hub = await InSettings();

        _server.SeedBoards(BoardSamples.Typical with { Board = BoardSamples.Typical.Board with { Columns = ["Backlog", "Done"] } });
        await hub.Refresh(_url, Token);

        Assert.Equal(["Backlog", "Done"], hub.EditableColumns.Select(static c => c.Name), StringComparer.Ordinal);
    }
}
