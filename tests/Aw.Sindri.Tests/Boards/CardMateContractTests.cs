using Aw.Sindri.Core.Boards;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The rights of a card's Mate as the card of W9 lists them, and the answer route that passes nothing on yet.</summary>
public sealed class CardMateContractTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_table_holds_each_right_of_the_card()
    {
        var byVerdict = Enum.GetValues<CardMateAction>().ToLookup(CardMateRights.For);

        Assert.Equal(
            [CardMateAction.ReadCard, CardMateAction.PushToOwnBranch, CardMateAction.AnswerOwnThreads, CardMateAction.RunStepAgain, CardMateAction.MoveOwnCard, CardMateAction.UpdatePullText],
            byVerdict[CardMateVerdict.Alone]);
        Assert.Equal([CardMateAction.Merge, CardMateAction.Deploy, CardMateAction.DeleteOrClose, CardMateAction.ExceedBudget, CardMateAction.WriteToPeople], byVerdict[CardMateVerdict.Asks]);
        Assert.Equal(
            [CardMateAction.ChangeOwnRights, CardMateAction.TouchOtherCard, CardMateAction.AnswerWithoutOwnerWords, CardMateAction.SwitchHandsOff],
            byVerdict[CardMateVerdict.Never]);
        Assert.Equal(CardMateVerdict.Never, CardMateRights.For((CardMateAction)999));
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_answer_route_refuses_as_not_built()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        var answer = await host.Http.Ask(Post("/sindri/board-cards/answer", """{"card":"crd-1","question":"q-1","choice":"B","words":"keep the old name"}""", Human(host.Token.Value)));

        Assert.Contains("SND-BOARD-012", answer.Body, StringComparison.Ordinal);
    }
}
