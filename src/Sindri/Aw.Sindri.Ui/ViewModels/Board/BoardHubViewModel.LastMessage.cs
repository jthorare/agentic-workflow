using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the open card's agent step said last (<see cref="BoardHubViewModel"/>, continued; issue 6762).</summary>
internal sealed partial class BoardHubViewModel
{
    // why: a message costs Sindri a read of a whole conversation, so only the open card asks, and only when its run has moved since
    private void LoadLastMessage()
    {
        if (_url is { } url && SelectedCard is { } card && !string.Equals(card.LastMessageReadFor, card.RunPlace, StringComparison.Ordinal))
        {
            _ = LoadLastMessageAsync(url, card);
        }
    }

    private async Task LoadLastMessageAsync(Uri url, BoardCardViewModel card)
    {
        var (run, place) = (card.LatestRunId, card.RunPlace);
        card.LastMessageReadFor = place;
        if (!string.Equals(card.LastMessageRun, run, StringComparison.Ordinal))
        {
            (card.LastMessage, card.LastMessageRun) = (null, run);   // another run: nothing of the old one stays
        }

        if (run.Length == 0)
        {
            return;
        }

        var message = new StepMessageViewModel(token => _api.LastStepMessage(url, run, token));
        await message.Load(CancellationToken.None).ConfigureAwait(true);
        if (string.Equals(card.LastMessageReadFor, place, StringComparison.Ordinal))
        {
            card.LastMessage = message.HasEndedStep ? message : null;
        }
    }
}
