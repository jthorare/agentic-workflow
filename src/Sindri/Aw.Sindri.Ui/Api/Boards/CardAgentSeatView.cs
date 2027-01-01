namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The seat of a card, the field 'agent' of GET /sindri/board-cards/{card}: who works there and where typed text goes (issue 6030).</summary>
internal sealed record CardAgentSeatView(long Generation = 0, string Occupant = "", string State = "", string Route = "", bool Resumable = false, IReadOnlyList<CardSeatWaitingView>? Waiting = null, CardSeatRefusalView? Refusal = null, CardSeatQuestionView? Question = null, CardSeatRecoveryView? Recovery = null, string? Session = null, CardSeatRefusalView? LastFailure = null, IReadOnlyList<CardSeatChoiceView>? Choices = null, string? Provider = null, string? Model = null);
