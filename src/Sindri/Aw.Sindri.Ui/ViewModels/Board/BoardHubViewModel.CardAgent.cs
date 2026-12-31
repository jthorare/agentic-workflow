using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The button with the card's agent, and the switch to another one (<see cref="BoardHubViewModel"/>, continued; issue 5696).</summary>
internal sealed partial class BoardHubViewModel
{
    private const string StepOccupant = "step";

    // the outcomes that put the picked agent on the card; any other one leaves the old agent there
    private static readonly string[] _switchedOutcomes = ["started", "resumed"];

    // a switch whose answer was lost, by card: the same press again sends the same request, so Sindri never switches twice
    private readonly Dictionary<string, (CardWakeBody Body, string? Session)> _unsureSwitches = new(StringComparer.Ordinal);
    private readonly HashSet<string> _switchingCards = new(StringComparer.Ordinal);

    /// <summary>The agent on the selected card, and the list to pick another one from.</summary>
    public ModelPickerViewModel CardAgent => field ??= new ModelPickerViewModel(_api, () => _url, SwitchAgent);

    private void SyncCardAgent() => CardAgent.Show(
        IsStoredCard && SelectedCard is { } card && Seat?.Agent is { } seat && HasShownSeat(seat) ? PlaceOf(card.Id, seat) : null);

    private static bool HasShownSeat(CardAgentSeatView seat) =>
        BoardText.Clean(seat.Provider).Length > 0
        || string.Equals(seat.Occupant, StepOccupant, StringComparison.Ordinal)
        || string.Equals(seat.State, "starting", StringComparison.Ordinal);

    private static ModelPickerPlace PlaceOf(string card, CardAgentSeatView seat) => new(
        card,
        BoardText.Clean(seat.Provider),
        BoardText.Clean(seat.Model) is { Length: > 0 } model ? model : null,
        string.Create(CultureInfo.InvariantCulture, $"{seat.Generation}|{seat.Session}|{seat.LastFailure}"),
        string.Equals(seat.Occupant, StepOccupant, StringComparison.Ordinal) ? Labels.PickerStepLocked : null);

    // true once Sindri took the switch; else the card says why not, and the button goes back to the old name
    private async Task<bool> SwitchAgent(string agent, CancellationToken cancellationToken)
    {
        if (_url is not { } url || SelectedCard is not { } card || Seat?.Agent is not { } seat || !_switchingCards.Add(card.Id))
        {
            return false;
        }

        try
        {
            _ = _pressNotes.Remove(card.Id);
            card.SaySwitch(string.Empty);
            var body = SwitchRequest(card.Id, agent, seat);
            var woke = await _api.WakeCardAgent(url, body, cancellationToken).ConfigureAwait(true);
            var taken = woke.IsSuccess && _switchedOutcomes.Contains(woke.Value.Outcome, StringComparer.Ordinal);
            KeepSwitch(body, seat.Session, woke.IsError ? MayBeKept(woke.Error) : !taken && !string.Equals(woke.Value.Outcome, "cancelled", StringComparison.Ordinal));
            if (!taken)
            {
                SaySwitchIfOpen(card, seat, RefusalWords(body, woke));
                _ = LoadReplies(CancellationToken.None);   // why: the seat may have changed since; not awaited, so the old name is back at once
                return false;
            }

            SaySwitchIfOpen(card, seat, BoardText.Clean(woke.Value.Warning));
            await Refresh(url, cancellationToken).ConfigureAwait(true);
            await LoadReplies(cancellationToken).ConfigureAwait(true);
            return true;
        }
        finally
        {
            _ = _switchingCards.Remove(card.Id);
        }
    }

    private void SaySwitchIfOpen(BoardCardViewModel card, CardAgentSeatView seat, string words)
    {
        if (!ReferenceEquals(SelectedCard, card))
        {
            return;
        }

        card.SaySwitch(words);
        if (words.Length > 0)
        {
            _pressNotes[card.Id] = new PressNote(At: null, seat.LastFailure);
        }
    }

    private static string RefusalWords(CardWakeBody body, Result<CardWakeResult> woke)
    {
        if (woke.IsError)
        {
            return BoardText.Clean(woke.Error.Message);
        }

        var line = StartLineFor(body, woke.Value);
        return line.Length > 0 ? line : string.Equals(woke.Value.Outcome, "cancelled", StringComparison.Ordinal) ? Labels.PickerSwitchCancelled : string.Empty;
    }

    private CardWakeBody SwitchRequest(string card, string agent, CardAgentSeatView seat) =>
        _unsureSwitches.TryGetValue(card, out var sent) && sent.Body.ExpectSeat == seat.Generation
        && string.Equals(sent.Body.Provider, agent, StringComparison.Ordinal) && string.Equals(sent.Session, seat.Session, StringComparison.Ordinal)
            ? sent.Body
            : new CardWakeBody(Guid.NewGuid().ToString("D"), card, string.Empty, "owner", ExpectSeat: seat.Generation, Provider: agent);

    private void KeepSwitch(CardWakeBody body, string? session, bool unsure)
    {
        if (unsure)
        {
            _unsureSwitches[body.Card] = (body, session);
        }
        else
        {
            _ = _unsureSwitches.Remove(body.Card);
        }
    }

    private static bool MayBeKept(Error error) => KeptRefusal.Of(error) != false && !_nothingKept.Contains(error.Code, StringComparer.Ordinal);
}
