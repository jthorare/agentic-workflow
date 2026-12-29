using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>"Try it" (continued): an agent writes or repairs the workshop file (issue 6114). The agent starts nothing; a person approves as before.</summary>
internal sealed partial class TryItViewModel
{
    private (string Board, string Card)? _setupCard;

    /// <summary>Opens a card of a board in the app.</summary>
    internal Action<string, string>? OpenCard { get; set; }

    /// <summary>The four steps of a first setup.</summary>
    public IReadOnlyList<RecipeStepRow> Guide => GuideStep is not { } at ? [] : [.. Labels.RecipeSteps.Select((text, i) => new RecipeStepRow(text, i == at))];

    public bool HasGuide => GuideStep is not null;

    // why: a repo whose file a person wrote needs no guide, so the later steps show it only on the card that was made to write one
    private int? GuideStep => Stage switch
    {
        TryStage.NoFile => 0,
        TryStage.Asked => 1,
        TryStage.Ask when IsSetupCard => 2,
        TryStage.Starting when IsSetupCard => 3,
        _ => null,
    };

    private bool IsSetupCard => string.Equals(_target?.Title, Labels.RecipeCardTitle(_repo), StringComparison.Ordinal);

    /// <summary>Makes the repo's setup card, or finds it again, and starts its agent.</summary>
    internal async Task AskAgent()
    {
        if (!CanAskAgent || IsBusy || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        Busy(busy: true);
        SetNote(string.Empty);
        var problem = await MakeSetupCard(address, _repo, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        if (problem.Length > 0)
        {
            SetNote(problem);
        }
    }

    /// <summary>Shows the card the agent works on.</summary>
    internal void OpenSetupCard()
    {
        if (_setupCard is { } card)
        {
            OpenCard?.Invoke(card.Board, card.Card);
        }
    }

    /// <summary>Tells the card's agent why the app didn't start.</summary>
    internal async Task AskFix()
    {
        if (!CanAskFix || IsBusy || _target is not { } target || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        Busy(busy: true);
        var woke = await Wake(address, target.Card, RecipeAsk.Fix(Text, Lines), token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        SetNote(woke.IsError ? Labels.CardStartFailed(woke.Error, resumes: false) : Labels.RecipeFixAsked + " " + Labels.CardStartOutcome(woke.Value.Outcome));
    }

    // Says why the agent isn't at work, or nothing when it is and the state says so.
    private async Task<string> MakeSetupCard(Uri address, string repo, CancellationToken token)
    {
        var (board, card, problem) = await FindSetupCard(address, repo, token).ConfigureAwait(true);
        if (card is null || token.IsCancellationRequested)
        {
            return problem;
        }

        if (await Brief(address, card, token).ConfigureAwait(true) is { } unsaved)
        {
            return unsaved.Message;
        }

        var woke = await Wake(address, card.Id, string.Empty, token).ConfigureAwait(true);
        if (woke.IsError)
        {
            return Labels.CardStartFailed(woke.Error, resumes: false);
        }

        if (!token.IsCancellationRequested)
        {
            _setupCard = (board, card.Id);
            Show(TryStage.Asked, Labels.RecipeAskedTitle, Labels.RecipeAskedText + " " + Labels.CardStartOutcome(woke.Value.Outcome));
        }

        return string.Empty;
    }

    // One card for each repo: a second press finds it by its key.
    private async Task<(string Board, BoardCardRowView? Card, string Problem)> FindSetupCard(Uri address, string repo, CancellationToken token)
    {
        var boards = await api.ListBoards(address, token).ConfigureAwait(true);
        if (boards.IsError)
        {
            return (string.Empty, null, boards.Error.Message);
        }

        var board = (boards.Value.Boards ?? []).FirstOrDefault(b => string.Equals(b.Repo, repo, StringComparison.Ordinal));
        if (board is null || token.IsCancellationRequested)
        {
            return (string.Empty, null, Labels.RecipeNoBoard);
        }

        var added = await api.AddBoardCard(address, new AddBoardCardBody(board.Id, Labels.RecipeCardTitle(repo), LocalKey: "workshop-setup:" + repo), token).ConfigureAwait(true);
        return added.IsError ? (board.Id, null, added.Error.Message)
            : added.Value.Card is { } card ? (board.Id, card, string.Empty)
            : (board.Id, null, SindriUiErrors.BadAnswer.With("the answer names no card").Message);
    }

    // why: the notes are a new agent's first message. A card that has them already keeps what a person wrote there
    private async Task<Error?> Brief(Uri address, BoardCardRowView card, CancellationToken token)
    {
        if (card.Notes?.Contains(RecipeAsk.Brief, StringComparison.Ordinal) == true)
        {
            return null;
        }

        var notes = string.IsNullOrEmpty(card.Notes) ? RecipeAsk.Brief : card.Notes + "\n\n" + RecipeAsk.Brief;
        var saved = await api.SetBoardCardDetails(address, new SetBoardCardDetailsBody(card.Id, notes, Priority: null, Due: null, Labels: null), token).ConfigureAwait(true);
        return saved.IsError ? saved.Error : null;
    }

    private Task<Result<CardWakeResult>> Wake(Uri address, string card, string text, CancellationToken token) =>
        api.WakeCardAgent(address, new CardWakeBody(Guid.NewGuid().ToString("D"), card, text, "owner"), token);
}
