using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the word of a card's agent does: the column's next skill, the next column, or a card that asks the person.</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Done_sends_the_columns_next_skill_and_the_card_shows_it()
    {
        var (rig, card) = await Sent(_two);

        _ = (await Finisher(rig, card, _agent)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done))).Value;
        await rig.CatchUp();

        Assert.Equal(["rootCause", "review"], rig.Columns.Sent.Select(static s => s.Skill), StringComparer.Ordinal);
        Assert.EndsWith(":1:2", rig.Columns.Sent[1].EventKey, StringComparison.Ordinal);
        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((Doing, "2 of 2: review"), (shown.Column, shown.AutoMove?.Text));
    }
}
