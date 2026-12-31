using Aw.Sindri.Ui.Api.Workflows;
using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The questions the cards' runs ask (<see cref="BoardHubViewModel"/>, continued; issue 6351).</summary>
internal sealed partial class BoardHubViewModel
{
    // why: the card says a question is open, and only the run says which step asks and with what choices
    private void LoadQuestions(Uri url)
    {
        foreach (var card in _cards.Values)
        {
            if (card.HasWaitingQuestion && !string.Equals(card.QuestionReadFor, card.DrawnAs, StringComparison.Ordinal))
            {
                _ = LoadQuestionAsync(url, card);
            }
        }
    }

    private async Task LoadQuestionAsync(Uri url, BoardCardViewModel card)
    {
        var (run, drawn) = (card.LatestRunId, card.DrawnAs);
        card.QuestionReadFor = drawn;
        while (true)
        {
            var read = await _api.WorkflowRun(url, run, CancellationToken.None).ConfigureAwait(true);
            if (!string.Equals(card.DrawnAs, drawn, StringComparison.Ordinal))
            {
                return;   // drawn anew since, and read again for that
            }

            if (!read.IsError)
            {
                Offer(card, run, read.Value);
                if (ReferenceEquals(card, SelectedCard))
                {
                    FollowDecision();   // a decision the card's buttons now answer gives way to the next one
                }

                return;
            }

            // why: a run that waits on a person may cause no further event, so no board read would ask again
            await Task.Delay(SessionReadEvery, _clock, CancellationToken.None).ConfigureAwait(true);
            if (!string.Equals(card.DrawnAs, drawn, StringComparison.Ordinal) || !_cards.ContainsValue(card))
            {
                return;
            }
        }
    }

    // why: the card's line names the first step that asks, so buttons are offered only when that is the one step asking
    private static void Offer(BoardCardViewModel card, string run, WorkflowRunView read)
    {
        List<NodeRunView> asking = [.. read.Nodes.Where(static n => n.Question is not null).Take(2)];
        if (asking is [{ Question: { Choices: { Count: > 0 } choices } question } node])
        {
            card.ShowQuestion(
                new CardOpenQuestion(run, node.Node, node.ItemIndex, question.Ask),
                CardReplyChoice.Of(choices, question.Recommended, canChoose: true),
                question.Question,
                question.Observed);
        }
        else
        {
            card.ShowQuestion(question: null, [], text: null, observed: null);
        }
    }

    // after an answer, taken or refused: the next question can look the same on the board, and a refused one may have been asked again
    private void ReadQuestionAgain(BoardCardViewModel card)
    {
        card.QuestionReadFor = null;
        if (_url is { } url)
        {
            LoadQuestions(url);
        }
    }

    private async Task<Error?> AnswerCardQuestionAsync(CardOpenQuestion question, string choice, string? note, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri is not connected");
        }

        var body = new AnswerStepBody(Choice: choice, Item: AnswerStepBody.LoopItem(question.Item), Ask: question.Ask, Note: note);
        var sent = await _api.AnswerStep(url, question.Run, question.Node, body, cancellationToken).ConfigureAwait(true);
        if (sent.IsError)
        {
            return sent.Error;
        }

        ScheduleFollowUpRefresh(url);   // the answer moves the run, and may start its re-run
        return null;
    }
}
