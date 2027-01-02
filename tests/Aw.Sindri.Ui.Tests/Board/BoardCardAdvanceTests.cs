using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6340: advancing a card into a done column asks once when its pull request isn't known to be merged.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardAdvanceTests
{
    private const string Open = "PR #42 is still open. Move the card to Done?";
    private const string Draft = "PR #42 is still a draft. Move the card to Done?";
    private const string Closed = "PR #42 was closed without a merge. Move the card to Done?";
    private const string NotKnown = "Sindri doesn't know if PR #42 merged. Move the card to Done?";

    private readonly List<string> _moves = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardCardPorts Ports => new(
        (_, _) => Task.FromResult<Error?>(null),
        new FakeLauncher().OpenUri,
        MoveCard: (card, column, _) =>
        {
            _moves.Add(column);
            card.ApplyColumn(column);
            return Task.FromResult<Error?>(null);
        });

    private static BoardCardView Served(string? state, string column = "In Review")
    {
        var pr = state switch { "open" => BoardSamples.Pr(42), "draft" => BoardSamples.Pr(42, draft: true), _ => null };
        var card = BoardSamples.Card("crd_1", column, "Rate limit the export", pr, sessions: 1);
        return card with
        {
            Card = card.Card with { PrimaryPr = state is null ? null : "acme/app#42" },
            PrMerged = state switch { "merged" => true, "closed" => false, _ => null },
        };
    }

    private BoardCardViewModel Card(string? state, string column = "In Review")
    {
        var card = new BoardCardViewModel(Served(state, column), Ports);
        card.SetQuickActionContext(new BoardCardQuickActionContext(["Drafts", "In Review", "Done"], [], new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
        return card;
    }

    [Theory]
    [InlineData("open", Open)]
    [InlineData("draft", Draft)]
    [InlineData("closed", Closed)]
    [InlineData("unknown", NotKnown)]
    public async Task Advance_to_Done_says_what_is_known_and_moves_only_after_a_yes(string state, string question)
    {
        var card = Card(state);

        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Equal((true, question, "In Review"), (card.IsAskingAdvance, card.AdvanceQuestion, card.Column));
        Assert.Empty(_moves);

        await card.ConfirmAdvanceAsync(Token);
        await card.ConfirmAdvanceAsync(Token);   // a second press finds no question

        Assert.Equal((false, string.Empty, "Done", "Moved to Done"), (card.IsAskingAdvance, card.AdvanceQuestion, card.Column, card.QuickActionStatusText));
        Assert.Equal(["Done"], _moves, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Keep_leaves_the_card_and_the_next_press_asks_again()
    {
        var card = Card("open");
        await card.RunPrimaryQuickActionAsync(Token);

        card.KeepColumn();
        await card.ConfirmAdvanceAsync(Token);

        Assert.Equal((false, "In Review"), (card.IsAskingAdvance, card.Column));
        Assert.Empty(_moves);

        await card.RunPrimaryQuickActionAsync(Token);
        Assert.True(card.IsAskingAdvance);
    }

    [Fact]
    public async Task The_menus_Advance_asks_too()
    {
        var card = Card("draft");

        await card.ExecuteQuickActionAsync(card.QuickActionMenuItems.First(static a => a.Kind == BoardCardQuickActionKind.MoveToColumn), Token);

        Assert.Equal((true, Draft), (card.IsAskingAdvance, card.AdvanceQuestion));
        Assert.Empty(_moves);
    }

    [Theory]
    [InlineData(null, "In Review", "Done")]       // no pull request
    [InlineData("merged", "In Review", "Done")]
    [InlineData("open", "Drafts", "In Review")]   // not a done column
    public async Task Nothing_to_ask_moves_with_one_press(string? state, string from, string to)
    {
        var card = Card(state, from);

        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Equal((false, to), (card.IsAskingAdvance, card.Column));
        Assert.Equal([to], _moves, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_drag_or_a_picked_column_never_asks()
    {
        var card = Card("open");

        await card.MoveTo("Done", Token);

        Assert.Equal((false, "Done"), (card.IsAskingAdvance, card.Column));
    }

    [Fact]
    public async Task The_question_follows_what_the_board_reads()
    {
        var card = Card("draft");
        await card.RunPrimaryQuickActionAsync(Token);

        card.Update(Served("open"));
        Assert.Equal((true, Open), (card.IsAskingAdvance, card.AdvanceQuestion));

        card.Update(Served("merged"));
        Assert.Equal((false, string.Empty), (card.IsAskingAdvance, card.AdvanceQuestion));

        card.Update(Served("open"));
        Assert.False(card.IsAskingAdvance);
    }

    [Fact]
    public async Task The_question_goes_when_the_card_leaves_its_column()
    {
        var card = Card("open");
        await card.RunPrimaryQuickActionAsync(Token);
        Assert.True(card.IsAskingAdvance);

        card.Update(Served("open", "Drafts"));

        Assert.False(card.IsAskingAdvance);
    }
    [Fact]
    public async Task A_yes_while_the_card_is_already_moving_does_nothing()
    {
        var moving = new TaskCompletionSource<Error?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var card = new BoardCardViewModel(Served("open"), Ports with
        {
            MoveCard = (_, column, _) =>
            {
                _moves.Add(column);
                return moving.Task;
            },
        });
        card.SetQuickActionContext(new BoardCardQuickActionContext(["Drafts", "In Review", "Done"], [], new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
        await card.RunPrimaryQuickActionAsync(Token);

        var drag = card.MoveTo("Drafts", Token);
        await card.ConfirmAdvanceAsync(Token);
        Assert.Equal(["Drafts"], _moves, StringComparer.Ordinal);

        card.KeepColumn();
        await card.RunPrimaryQuickActionAsync(Token);
        Assert.False(card.IsAskingAdvance);   // nor does it ask again

        moving.SetResult(result: null);
        await drag;
        await card.RunPrimaryQuickActionAsync(Token);
        Assert.True(card.IsAskingAdvance);
    }
}
