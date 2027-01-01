using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// "Try it" (continued): an agent writes the workshop file (issue 6114). The agent starts nothing; a person approves as before.
/// Ported from Clawban, blood/screens/work/trial.blood and blood/screens/workshop/setup.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
internal sealed partial class TryItViewModel
{
    private (string Board, string Card)? _setupCard;
    private bool _isSetupCard;
    private bool _isBeingSetUp;
    private CardWakeBody? _wake;

    /// <summary>Opens a card of a board in the app.</summary>
    internal Action<string, string>? OpenCard { get; set; }

    /// <summary>The four steps of a first setup.</summary>
    public IReadOnlyList<RecipeStepRow> Guide => GuideStep is not { } at ? [] : [.. Labels.RecipeSteps.Select((text, i) => new RecipeStepRow(text, i == at))];

    public bool HasGuide => GuideStep is not null;

    /// <summary>What is left after the setup card's app started; empty otherwise.</summary>
    public string Left => IsLive && _isSetupCard ? Labels.RecipeWorks(_repo) : string.Empty;

    public bool HasLeft => Left.Length > 0;

    // why: a repo whose file a person wrote needs no guide, so the later steps show it only on a setup card
    private int? GuideStep
    {
        get
        {
            if (Stage is TryStage.NoFile or TryStage.Asked)
            {
                return Stage == TryStage.NoFile ? 0 : 1;
            }

            if (!_isSetupCard || Stage is not (TryStage.Ask or TryStage.Starting))
            {
                return null;
            }

            return Stage == TryStage.Ask ? 2 : 3;
        }
    }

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
        var problem = await MakeSetupCard(address, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        if (problem.Length > 0)
        {
            SetNote(problem);
            ShowAll();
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

    // What the boards say about this repo's setup card. A read that fails says nothing; the button's press reports it.
    private async Task ReadSetup(Uri address, CancellationToken token)
    {
        (_isSetupCard, _isBeingSetUp, _hasNoBoard) = (false, false, false);
        var (board, view, _) = await ReadBoard(address, token).ConfigureAwait(true);
        if (view is null || token.IsCancellationRequested)
        {
            return;
        }

        _isSetupCard = _target is { } target && SetupCards.Is(board, _repo, target.Card);
        if (SetupCards.Open(view, _repo) is { } open && SetupCards.HasAgent(open))
        {
            _setupCard = (board, open.Card.Id);
            _isBeingSetUp = true;
        }
    }

    private void ShowNoFile()
    {
        if (_isBeingSetUp)
        {
            Show(TryStage.Asked, Labels.RecipeAskedTitle, Labels.RecipeAskedText);
        }
        else
        {
            Show(TryStage.NoFile, Labels.TryNoFileTitle, Labels.TryNoFileText);
        }
    }

    private async Task<(string Board, ComposedBoardView? View, string Problem)> ReadBoard(Uri address, CancellationToken token)
    {
        var boards = await api.ListBoards(address, token).ConfigureAwait(true);
        if (boards.IsError)
        {
            return (string.Empty, null, boards.Error.Message);
        }

        var board = PickBoard(boards.Value.Boards ?? []);
        if (board is null || token.IsCancellationRequested)
        {
            return (string.Empty, null, Labels.RecipeNoBoard);
        }

        var read = await api.GetBoard(address, board.Id, token).ConfigureAwait(true);
        return read.IsError ? (board.Id, null, read.Error.Message) : (board.Id, read.Value.Board, read.Value.Board is null ? Labels.RecipeNoBoard : string.Empty);
    }

    private BoardRowView? PickBoard(IReadOnlyList<BoardRowView> boards) =>
        (_target?.BoardId is { Length: > 0 } preferred ? boards.FirstOrDefault(b => string.Equals(b.Id, preferred, StringComparison.Ordinal) && string.Equals(b.Repo, _repo, StringComparison.Ordinal)) : null)
        ?? boards.FirstOrDefault(b => string.Equals(b.Repo, _repo, StringComparison.Ordinal));

    // Says why the agent isn't at work, or nothing when the state says what happened.
    private async Task<string> MakeSetupCard(Uri address, CancellationToken token)
    {
        var (board, view, unread) = await ReadBoard(address, token).ConfigureAwait(true);
        if (view is null || token.IsCancellationRequested)
        {
            _hasNoBoard = string.Equals(unread, Labels.RecipeNoBoard, StringComparison.Ordinal);
            return unread;
        }

        if (SetupCards.Open(view, _repo) is { } running && SetupCards.HasAgent(running))
        {
            _setupCard = (board, running.Card.Id);
            Show(TryStage.Asked, Labels.RecipeAskedTitle, Labels.RecipeAskedText);
            return string.Empty;
        }

        var (card, problem) = await FindSetupCard(address, view, token).ConfigureAwait(true);
        if (card is null || token.IsCancellationRequested)
        {
            return problem;
        }

        if (await Brief(address, card, token).ConfigureAwait(true) is { } unsaved)
        {
            return unsaved.Message;
        }

        _setupCard = (board, card.Id);
        var woke = await Wake(address, card.Id, string.Empty, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return string.Empty;
        }

        if (woke.IsError)
        {
            return Labels.RecipeNotStarted(woke.Error);
        }

        Show(TryStage.Asked, Labels.RecipeAskedTitle, Labels.RecipeAsked(woke.Value.Outcome));
        return string.Empty;
    }

    private async Task<(BoardCardRowView? Card, string Problem)> FindSetupCard(Uri address, ComposedBoardView view, CancellationToken token)
    {
        if (SetupCards.Open(view, _repo) is { } open)
        {
            return (open.Card, string.Empty);
        }

        for (var number = 1; number <= SetupCards.Most && !token.IsCancellationRequested; number++)
        {
            var key = SetupCards.Key(_repo, number);
            if (SetupCards.IsClosed(view, SetupCards.Id(view.Board.Id, key)))
            {
                continue;
            }

            var added = await api.AddBoardCard(address, new AddBoardCardBody(view.Board.Id, Labels.RecipeCardTitle(_repo), LocalKey: key), token).ConfigureAwait(true);
            if (added.IsError || added.Value.Card is not { } card)
            {
                return (null, added.IsError ? added.Error.Message : SindriUiErrors.BadAnswer.With("the answer names no card").Message);
            }

            // why: a card that was there already and that the board no longer shows is one it archived
            if (added.Value.Changed)
            {
                return (card, string.Empty);
            }
        }

        return (null, Labels.RecipeTooMany);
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

    // why: a lost answer keeps the request id, so a second press never starts or tells an agent twice
    private async Task<Result<CardWakeResult>> Wake(Uri address, string card, string text, CancellationToken token)
    {
        var body = _wake is { } before && string.Equals(before.Card, card, StringComparison.Ordinal) && string.Equals(before.Text, text, StringComparison.Ordinal)
            ? before
            : new CardWakeBody(Guid.NewGuid().ToString("D"), card, text, "owner");
        _wake = body;
        var woke = await api.WakeCardAgent(address, body, token).ConfigureAwait(true);
        if (!woke.IsError || KeptRefusal.Of(woke.Error) == false)
        {
            _wake = null;
        }

        return woke;
    }
}
