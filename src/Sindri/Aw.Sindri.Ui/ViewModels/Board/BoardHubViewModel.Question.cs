using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The questions the cards' runs ask (<see cref="BoardHubViewModel"/>, continued; issue 6351).</summary>
internal sealed partial class BoardHubViewModel
{
    // why: the card says a question is open, and only the run says which step asks and with what choices
    private void LoadQuestions(Uri url)
    {
        foreach (var card in _cards.Values)
        {
            card.RaiseQuestion();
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
        var read = await _api.WorkflowRun(url, run, CancellationToken.None).ConfigureAwait(true);
        if (!string.Equals(card.DrawnAs, drawn, StringComparison.Ordinal))
        {
            return;   // drawn anew since, and read again for that
        }

        if (read.IsError)
        {
            card.QuestionReadFor = null;   // the next read of the board asks again
            return;
        }

        // two open questions can't share one row of buttons, so those are answered on the run's page
        List<NodeRunView> asking = [.. read.Value.Nodes.Where(static n => n.Question is { Choices.Count: > 0 }).Take(2)];
        if (asking is [{ Question: { Choices: { } choices } question } node])
        {
            card.ShowQuestion(
                new CardOpenQuestion(run, node.Node, node.ItemIndex, question.Ask),
                [.. choices.Select(c => new CardReplyChoice(c, BoardText.Clean(c), string.Equals(c, question.Recommended, StringComparison.Ordinal), CanChoose: true))]);
        }
        else
        {
            card.ShowQuestion(question: null, []);
        }
    }

    private async Task<Error?> AnswerCardQuestionAsync(CardOpenQuestion question, string choice, string? note, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri is not connected");
        }

        var body = new AnswerStepBody(Choice: choice, Item: question.Item > 0 ? question.Item : null, Ask: question.Ask, Note: note);
        var sent = await _api.AnswerStep(url, question.Run, question.Node, body, cancellationToken).ConfigureAwait(true);
        if (sent.IsError)
        {
            return sent.Error;
        }

        ScheduleFollowUpRefresh(url);   // the answer moves the run, and may start its re-run
        return null;
    }
}
