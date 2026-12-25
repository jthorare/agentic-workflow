namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The decision of the card in the panel (<see cref="BoardHubViewModel"/>, continued; issue 5251).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The open decision of the selected card.</summary>
    public CardDecisionViewModel Decision => field ??= NewDecision();

    private CardDecisionViewModel NewDecision()
    {
        var decision = new CardDecisionViewModel(_api, _clock, ScheduleFollowUpRefresh)
        {
            OnCardFace = run => SelectedCard?.AsksOnFace(run) == true,
        };
        decision.Redrawn += (_, _) => ReplyChanged();   // the reply box gives way to the decision's own buttons
        return decision;
    }

    // why: a read that fails or is left keeps what is shown; the next read of the board asks again
    private void FollowDecision() => _ = Decision.Follow(_url, SelectedCard?.DecisionId, CancellationToken.None);
}
