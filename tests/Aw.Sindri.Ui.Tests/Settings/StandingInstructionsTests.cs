using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Instructions;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' standing instructions: the board picker, unsaved text, and what the section says when it can't read.</summary>
[Lane(TestLane.Unit)]
public sealed class StandingInstructionsTests
{
    private readonly FakeSindriApi _server = new();

    public StandingInstructionsTests()
    {
        _server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Payments"), StandingInstructionsSamples.Board("brd_2", "Billing"));
        _server.SetStandingBoard("brd_1", "Payments rules.");
        _server.SetStandingBoard("brd_2", "Billing rules.");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<StandingInstructionsViewModel> Read()
    {
        var card = StandingInstructionsSamples.Card(_server);
        await card.Refresh(Token);
        return card;
    }

    private static async Task Pick(StandingInstructionsViewModel card, string id)
    {
        card.SelectedBoard = card.Boards.Single(b => string.Equals(b.Id, id, StringComparison.Ordinal));
        await card.Refresh(Token);
    }

    [Fact]
    public async Task The_first_board_is_chosen_and_its_text_read()
    {
        var card = await Read();

        Assert.Equal("brd_1", card.SelectedBoard?.Id);
        Assert.Equal("Payments rules.", card.Board?.Text);
    }

    [Fact]
    public async Task Text_typed_for_a_board_is_kept_while_another_is_shown()
    {
        var card = await Read();
        card.Board!.Text = "Unsaved.";

        await Pick(card, "brd_2");

        Assert.Equal("Billing rules.", card.Board!.Text);
        Assert.Equal(Labels.InstructionsKeptFor("Payments"), card.KeptText);
        await Pick(card, "brd_1");
        Assert.Equal("Unsaved.", card.Board!.Text);
        Assert.False(card.HasKept);
    }

    [Fact]
    public async Task A_board_save_names_the_board()
    {
        var card = await Read();
        await Pick(card, "brd_2");
        card.Board!.Text = "Draft only.";

        await card.Board.Save(Token);

        var write = Assert.Single(_server.StandingWrites);
        Assert.Equal(("Draft only.", "brd_2"), (write.Text, write.Board));
    }

    [Fact]
    public async Task A_renamed_board_keeps_its_unsaved_text()
    {
        var card = await Read();
        card.Board!.Text = "Unsaved.";
        _server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Checkout"), StandingInstructionsSamples.Board("brd_2", "Billing"));

        await card.Refresh(Token);

        Assert.Equal("Checkout", card.SelectedBoard?.Name);
        Assert.Equal("Unsaved.", card.Board!.Text);
    }

    [Fact]
    public async Task A_removed_board_with_unsaved_text_stays_readable_and_cannot_be_saved()
    {
        var card = await Read();
        card.Board!.Text = "Unsaved.";
        _server.SeedBoards(StandingInstructionsSamples.Board("brd_2", "Billing"));

        await card.Refresh(Token);

        Assert.Equal(Labels.InstructionsRemovedBoard("Payments"), card.SelectedBoard?.Name);
        Assert.Equal("Unsaved.", card.Board!.Text);
        Assert.True(card.Board.IsReadOnly);
        Assert.False(card.Board.CanSave);
    }

    [Fact]
    public async Task A_removed_board_with_nothing_typed_gives_way_to_another_and_is_named()
    {
        var card = await Read();
        _server.SeedBoards(StandingInstructionsSamples.Board("brd_2", "Billing"));

        await card.Refresh(Token);

        Assert.Equal("brd_2", card.SelectedBoard?.Id);
        Assert.Equal(Labels.InstructionsBoardGone("Payments"), card.BoardNote);
    }

    [Fact]
    public async Task A_board_that_comes_back_is_no_longer_called_removed()
    {
        var card = await Read();
        _server.SeedBoards(StandingInstructionsSamples.Board("brd_2", "Billing"));
        await card.Refresh(Token);

        _server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Payments"), StandingInstructionsSamples.Board("brd_2", "Billing"));
        await card.Refresh(Token);

        Assert.False(card.HasBoardNote);
    }

    [Fact]
    public async Task A_board_list_that_cannot_be_read_is_said()
    {
        _server.BoardsError = new Aw.Kernel.Error("SND-API-011", Aw.Kernel.ErrorKind.Unavailable, "The views are behind.");

        var card = await Read();

        Assert.Equal(Labels.InstructionsBoardsFailed(_server.BoardsError), card.StateText);
    }

    [Fact]
    public async Task Boards_with_one_name_are_told_apart()
    {
        _server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Work", "acme/app"), StandingInstructionsSamples.Board("brd_2", "Work", "acme/api"));

        var card = await Read();

        Assert.Equal(["Work (acme/app)", "Work (acme/api)"], card.Boards.Select(static b => b.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task With_no_board_only_the_general_text_is_offered()
    {
        _server.SeedBoards();

        var card = await Read();

        Assert.False(card.HasBoards);
        Assert.Null(card.Board);
    }

    [Fact]
    public async Task With_Sindri_down_the_section_says_so()
    {
        _server.GoDown();

        var card = await Read();

        Assert.Equal(Labels.InstructionsDown, card.StateText);
    }

    [Fact]
    public async Task An_older_Sindri_is_named()
    {
        _server.StandingReadError = SindriUiErrors.BadStatus.With(SindriErrorReading.BadStatusMessage("/sindri/instructions", System.Net.HttpStatusCode.NotFound));

        var card = await Read();

        Assert.Equal(Labels.InstructionsOlder, card.StateText);
        Assert.True(card.General.IsReadOnly);
    }

    [Fact]
    public async Task The_Settings_search_finds_the_section()
    {
        using var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { })
        {
            StandingInstructions = await Read(),
        };

        settings.Filter = "standing";

        Assert.Equal([SettingsSection.Instructions], settings.SectionList.Select(static e => e.Section));
        Assert.True(settings.ShowsInstructions);
    }
}
