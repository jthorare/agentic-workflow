using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A paste that names a column the board lacks writes nothing (issue 6102).</summary>
public sealed partial class PastedIssueCardTests
{
    [Fact]
    public async Task A_column_the_board_lacks_leaves_a_removed_card_removed()
    {
        var h = await Start();
        using var human = h.Boards.Human();
        var card = await Add(h, "AW-12");
        await Remove(h, card.Id);

        var added = await Service(h).Handle(new UpsertBoardCardRequest(_repoBoard.Value, "AW-12") { TitleMayNameIssue = true, Column = "Nowhere" }, Token);

        Assert.True(added.IsError);
        Assert.True((await h.Detail(card.Id)).Card.Removed);
    }
}
