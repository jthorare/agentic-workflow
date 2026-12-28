using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a board card's actions call: Open in Rex, opening its PR link, and Clawban card operations (Start, Move, Hands-off, Select detail, Peek terminal, Run workflow).</summary>
/// <param name="FocusRex">Asks Sindri to focus a Rex block; returns null on success, or the refusal.</param>
/// <param name="OpenLink">Asks the system to open an https link; returns whether it opened.</param>
/// <param name="StartCard">Starts work for a card with the text to send, empty for none; returns null on success, or an error.</param>
/// <param name="MoveCard">Moves a card to another column; returns null on success, or an error.</param>
/// <param name="SetHandsOff">Toggles a card's hands-off flag; returns null on success, or an error.</param>
/// <param name="SelectCard">Opens the right card detail panel for the card.</param>
/// <param name="PeekCard">Opens the inline terminal peek preview for the card.</param>
/// <param name="RunWorkflow">Runs a workflow by slug with the card's JSON payload.</param>
/// <param name="FocusRexSession">Opens or focuses a live tmux-backed session in Rex when the card has no linked Rex block; returns null on success, or the refusal.</param>
/// <param name="OpenWorkflowRun">Navigates to the workflow run detail page ('workflow-run/&lt;runId&gt;') for the card's latest run.</param>
/// <param name="RemoveCard">Removes a card from its board; returns null on success, or an error.</param>
/// <param name="Clock">Clock used to render live elapsed times and heartbeat staleness; defaults to <see cref="TimeProvider.System"/>.</param>
/// <param name="RerunStep">Runs a failed run again from a step: the run, the step to start at, and true to continue the step on its saved branch.</param>
/// <param name="AnswerQuestion">Answers a run's question with a choice and an optional note; returns null on success, or the refusal.</param>
/// <param name="QuestionAnswered">Told after an answer was taken or refused, so the run is read again.</param>
/// <param name="ReadPulls">Reads the pull requests the card is linked to, its main one first.</param>
/// <param name="OpenReview">Opens Sindri's review page of one of them ('owner/name#42').</param>
internal sealed record BoardCardPorts(
    Func<string, CancellationToken, Task<Error?>> FocusRex,
    Func<Uri, CancellationToken, Task<bool>> OpenLink,
    Func<BoardCardViewModel, string, CancellationToken, Task<Error?>>? StartCard = null,
    Func<BoardCardViewModel, string, CancellationToken, Task<Error?>>? MoveCard = null,
    Func<BoardCardViewModel, bool, CancellationToken, Task<Error?>>? SetHandsOff = null,
    Action<BoardCardViewModel>? SelectCard = null,
    Action<BoardCardViewModel>? PeekCard = null,
    Func<BoardCardViewModel, string, CancellationToken, Task<Result<WorkflowRunStarted>>>? RunWorkflow = null,
    Func<string, CancellationToken, Task<Error?>>? FocusRexSession = null,
    Action<string>? OpenWorkflowRun = null,
    TimeProvider? Clock = null,
    Func<BoardCardViewModel, CancellationToken, Task<Error?>>? RemoveCard = null,
    Func<string, string, bool, CancellationToken, Task<Result<WorkflowRerunStarted>>>? RerunStep = null,
    Func<CardOpenQuestion, string, string?, CancellationToken, Task<Error?>>? AnswerQuestion = null,
    Action<BoardCardViewModel>? QuestionAnswered = null,
    Func<BoardCardViewModel, CancellationToken, Task<IReadOnlyList<string>>>? ReadPulls = null,
    Action<BoardCardViewModel, string>? OpenReview = null);
