using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The form of a marked fault (<see cref="FaultMarkViewModel"/>, continued): the sentence, where it goes, and the send.</summary>
internal sealed partial class FaultMarkViewModel
{
    /// <summary>The most characters of the sentence.</summary>
    public const int MaxSentence = 2000;

    private static readonly FaultTarget _newCard = new(Card: null, Labels.FaultNewCard);

    private FaultSender? _sender;
    private string? _sentBoard;
    private string? _preferredBoard;
    private string? _chosenBoard;
    private bool _loadingBoards;
    private bool _tells;

    /// <summary>Opens a card of a board in the app; null where the page can't, and then no button for it shows.</summary>
    internal Action<string, string>? OpenCard { get; init; }

    /// <summary>What the person says is wrong.</summary>
    public string Sentence
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            SendChanged();
        }
    } = string.Empty;

    /// <summary>The most characters of <see cref="Details"/>: with the longest sentence it still fits what an agent is told.</summary>
    public const int MaxDetails = 1500;

    /// <summary>Everything that goes along with the sentence, for the person to read and change before the send.</summary>
    public string Details
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(IsTextChanged));
        }
    } = string.Empty;

    /// <summary>The boards a new card can go on.</summary>
    public IReadOnlyList<FaultBoard> Boards
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsBoards));
        }
    } = [];

    /// <summary>True when there is a board to choose.</summary>
    public bool ShowsBoards => Boards.Count > 1;

    /// <summary>The chosen board.</summary>
    public FaultBoard? Board
    {
        get;
        set
        {
            if (Equals(field, value))
            {
                return;
            }

            Set(ref field, value);
            SendChanged();
            if (!_loadingBoards)
            {
                _chosenBoard = value?.Id ?? _chosenBoard;
                _ = LoadCards(CancellationToken.None);
            }
        }
    }

    /// <summary>Sets the default board for the active flow and clears any earlier manual pick.</summary>
    /// <param name="boardId">The originating board id, or null.</param>
    internal void PreferBoard(string? boardId)
    {
        (_preferredBoard, _chosenBoard) = (string.IsNullOrWhiteSpace(boardId) ? null : boardId, null);
        if (Boards.Count > 0 && ResolveBoard() is { } next && !Equals(next, Board))
        {
            WithoutChoosing(() => Board = next);
            _ = LoadCards(CancellationToken.None);
        }
    }

    /// <summary>A new card, then the board's open cards.</summary>
    public IReadOnlyList<FaultTarget> Targets { get; private set => Set(ref field, value); } = [_newCard];

    /// <summary>Where the fault goes.</summary>
    public FaultTarget Target
    {
        get;
        set
        {
            // why: a list that gets new rows sets its choice to nothing first
            Set(ref field, value ?? _newCard);
            OnChanged(nameof(MakesCard));
            OnChanged(nameof(SendLabel));
        }
    } = _newCard;

    /// <summary>True when a new card is made.</summary>
    public bool MakesCard => Target.Card is null;

    /// <summary>The main button's words.</summary>
    public string SendLabel => MakesCard ? Labels.FaultAddAndStart : Labels.FaultSendToAgent;

    /// <summary>True while it is on its way.</summary>
    public bool IsSending
    {
        get;
        private set
        {
            Set(ref field, value);
            SendChanged();
            OnChanged(nameof(CanMark));
        }
    }

    /// <summary>True when there is a part, a sentence and a board.</summary>
    public bool CanSend => CanPress && !IsSending;

    /// <summary>True while the main button's send is on its way.</summary>
    public bool IsStarting => IsSending && _tells;

    /// <summary>True while a card without an agent is on its way.</summary>
    public bool IsAdding => IsSending && !_tells;

    /// <summary>True when the main button is on. A busy button stays on, so the keyboard keeps its place; the other one is off.</summary>
    public bool CanStart => CanPress && !IsAdding;

    /// <summary>The same for the button that only makes the card.</summary>
    public bool CanAdd => CanPress && !IsStarting;

    private bool CanPress => HasPart && Board is not null && !string.IsNullOrWhiteSpace(Sentence);

    /// <summary>What became of the last fault, or empty.</summary>
    public string SentText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(WasSent));
            OnChanged(nameof(IsOpen));
        }
    } = string.Empty;

    /// <summary>True when a fault was sent and no new one is begun.</summary>
    public bool WasSent => SentText.Length > 0;

    /// <summary>The card the last fault went to, or null.</summary>
    public string? SentCard
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanOpenCard));
        }
    }

    /// <summary>True when the card can be opened from here.</summary>
    public bool CanOpenCard => SentCard is not null && OpenCard is not null;

    /// <summary>Opens the card the last fault went to.</summary>
    internal void OpenSentCard()
    {
        if (SentCard is { } card && _sentBoard is { } board)
        {
            OpenCard?.Invoke(board, card);
        }
    }

    /// <summary>Sends the fault. When it fails, everything stays for another press.</summary>
    /// <param name="start">Whether an agent starts on a new card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>When the answer is in.</returns>
    internal async Task Send(bool start, CancellationToken cancellationToken)
    {
        if (!CanSend || Board is not { } board)
        {
            return;
        }

        if (url() is not { } address)
        {
            Problem = Labels.FaultNotConnected;
            return;
        }

        _tells = start || !MakesCard;
        (IsSending, Problem) = (true, string.Empty);
        try
        {
            var fault = new MarkedFault(Sentence, Details, SendsPicture ? Picture : null);
            var sender = _sender ??= new FaultSender(api);
            var sent = Target.Card is { } card
                ? await sender.ToAgent(address, card, fault, cancellationToken).ConfigureAwait(true)
                : await sender.NewCard(address, board, fault, start, cancellationToken).ConfigureAwait(true);
            if (sent.IsError)
            {
                Problem = Labels.BoardActionFailed("send the fault", sent.Error);
                return;
            }

            (_sender, _draft, _made, _sentBoard) = (null, null, Details, board.Id);   // why: what is sent is no draft
            Sentence = string.Empty;
            (SentText, SentCard) = (sent.Value.Line, sent.Value.Card);
            Stop();
        }
        finally
        {
            IsSending = false;
        }
    }

    private void SendChanged()
    {
        OnChanged(nameof(CanSend));
        OnChanged(nameof(IsStarting));
        OnChanged(nameof(IsAdding));
        OnChanged(nameof(CanStart));
        OnChanged(nameof(CanAdd));
    }

    private async Task LoadBoards(CancellationToken cancellationToken)
    {
        if (url() is not { } address)
        {
            Problem = Labels.FaultNotConnected;
            return;
        }

        var read = await api.ListBoards(address, cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            Problem = Labels.BoardActionFailed("read the boards", read.Error);
            return;
        }

        WithoutChoosing(() =>
        {
            Boards = [.. (read.Value.Boards ?? []).Select(static b => new FaultBoard(b.Id, BoardText.Clean(b.Name), b.Repo))];
            Board = ResolveBoard();
        });
        Problem = Board is null ? Labels.FaultNoBoard : Problem;
        await LoadCards(cancellationToken).ConfigureAwait(true);
    }

    private void WithoutChoosing(Action work)
    {
        _loadingBoards = true;
        try
        {
            work();
        }
        finally
        {
            _loadingBoards = false;
        }
    }

    private FaultBoard? ResolveBoard() =>
        FindBoard(_chosenBoard) ?? FindBoard(_preferredBoard) ?? (Boards.Count > 0 ? Boards[0] : null);

    private FaultBoard? FindBoard(string? id) =>
        string.IsNullOrEmpty(id) ? null : Boards.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal));

    // why: without the cards a new card still works, so a read that fails only leaves the list short
    private async Task LoadCards(CancellationToken cancellationToken)
    {
        if (Board is not { } board || url() is not { } address)
        {
            return;
        }

        var read = await api.GetBoard(address, board.Id, cancellationToken).ConfigureAwait(true);
        if (!Equals(board, Board))
        {
            return;
        }

        var chosen = Target.Card;
        var cards = read.IsError ? [] : read.Value.Board?.Cards ?? [];
        Targets = [_newCard, .. cards.Where(static c => !BoardColumnViewModel.IsDoneName(c.Card.Column)).Select(static c => new FaultTarget(c.Card.Id, BoardText.Clean(c.Card.Title)))];
        Target = Targets.FirstOrDefault(t => string.Equals(t.Card, chosen, StringComparison.Ordinal)) ?? _newCard;
    }
}
