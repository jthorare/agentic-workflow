using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What is said between a person and the agent of one card. The typed text stays until Sindri took it. One text keeps one reply id until Sindri said what became
/// of it, so a send whose answer got lost can be tapped again and the agent never gets it twice. The app never sends again by itself.
/// </summary>
internal sealed partial class CardTalk : ObservableObject
{
    // About eight lines on the closed phone.
    private const int Short = 320;
    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly string _card;
    private readonly TimeProvider _clock;
    private CardReplyDetailView? _read;
    private readonly CardReplyTry _try = new();
    private readonly ReplyAim _aim = new();
    private readonly ObservableCollection<CardWaitingLine> _waiting = [];
    // why: in memory only, so a released reply can be given back. It is never written or logged.
    private readonly Dictionary<string, string> _queued = new(StringComparer.Ordinal);
    private readonly List<(CardReplyWaitingView Entry, DateTimeOffset Until)> _answered = [];
    private IReadOnlyList<CardReplyWaitingView> _held = [];
    // why: a text that comes back was meant for the agent it went to
    private readonly Dictionary<string, string> _meant = new(StringComparer.Ordinal);
    private string? _askedRelease;
    private string? _unsure;
    private string _said = string.Empty;
    private int _generation;
    private bool _whole;

    /// <summary>The talk of one stored card.</summary>
    /// <param name="api">Sindri.</param>
    /// <param name="address">Where it answers.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="clock">Tells which replies are from today.</param>
    /// <param name="memory">What the box keeps over a restart, or null.</param>
    internal CardTalk(ISindriApi api, Func<Uri> address, string card, TimeProvider clock, ICardMemory? memory = null)
    {
        (_api, _address, _card, _clock) = (api, address, card, clock);
        Send = new PhoneCommand(Press);
        Reload = new PhoneCommand(Read);
        AskRelease = new PhoneCommand(() => Ask(Place.Pending));
        KeepWaiting = new PhoneCommand(() => Ask(reply: null));
        Release = new PhoneCommand(Free);
        Dismiss = new PhoneCommand(Drop);
        ShowAll = new PhoneCommand(() =>
        {
            _whole = true;
            ShowSaid();
        });
        Restore(memory);
    }

    /// <summary>Gets or sets the text being typed.</summary>
    public string Draft
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            _aim.Types(Draft.Length > 0);
            DropStaleAsk();
            // The last reply arrived: its line goes once the next one is typed. Anything that went wrong stays.
            Note = Draft.Length > 0 && (Is(Note, CardLabels.Delivered) || Is(Note, CardLabels.Sent)) ? null : Note;
            OnChanged(nameof(CanSend));
            Store();
        }
    } = string.Empty;

    /// <summary>Gets what the agent said last, or its start while it is long.</summary>
    public string? LastMessage { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether there is more of it.</summary>
    public bool HasMore { get; private set => Set(ref field, value); }

    /// <summary>Gets the replies that arrived, oldest first.</summary>
    public IReadOnlyList<CardReplyLine> History { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether a reply arrived before.</summary>
    public bool HasHistory => History.Count > 0;

    /// <summary>Gets where a reply goes, or why none can be sent.</summary>
    public string Status { get; private set => Set(ref field, value); } = CardLabels.Checking;

    /// <summary>Gets a value indicating whether the last read failed.</summary>
    public bool ReadFailed { get; private set => Set(ref field, value); }

    /// <summary>Gets what reads the replies again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Gets what became of the last send or release, or null.</summary>
    public string? Note { get; private set => Set(ref field, value); }

    /// <summary>Gets the sentence of each reply that Sindri holds for the agent.</summary>
    public IReadOnlyList<CardWaitingLine> Waiting => _waiting;

    /// <summary>Gets a value indicating whether the box shows. It never goes while it holds text.</summary>
    public bool ShowsBox { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether a reply is being sent.</summary>
    public bool IsSending
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSend));
        }
    }

    /// <summary>Gets a value indicating whether Send does something.</summary>
    public bool CanSend => !IsSending && !string.IsNullOrWhiteSpace(Draft) && (TakesText || Again() is not null);

    /// <summary>Gets a value indicating whether a send of unknown fate holds the agent.</summary>
    public bool CanRelease { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the page asks if the person is sure.</summary>
    public bool AsksRelease { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether nothing of all this shows, so its frame would be empty.</summary>
    internal bool IsBlank => LastMessage is null && Note is null && Waiting.Count == 0 && Kept is null && Status.Length == 0 && !ShowsBox && !CanRelease;

    /// <summary>Gets the question of the card's run, or null.</summary>
    public string? Question { get; private set => Set(ref field, value); }

    /// <summary>Gets what sends the text once.</summary>
    public PhoneCommand Send { get; }

    /// <summary>Gets what asks whether to release.</summary>
    public PhoneCommand AskRelease { get; }

    /// <summary>Gets what takes that question back.</summary>
    public PhoneCommand KeepWaiting { get; }

    /// <summary>Gets what releases the send that was asked about.</summary>
    public PhoneCommand Release { get; }

    /// <summary>Gets what shows the whole last message.</summary>
    public PhoneCommand ShowAll { get; }

    private CardReplyPlace Place => new(_read?.Reply);

    private bool IsForAnother => _aim.IsForAnother(Aimed);

    // why: a text typed while no agent was seen was not for another one
    private bool WasForAnother => IsForAnother && !_aim.TypedForNobody;

    /// <summary>Reads the replies and where the next one goes. A failed read keeps what shows.</summary>
    /// <returns>The task.</returns>
    internal async Task Read()
    {
        var generation = ++_generation;
        var read = await _api.GetCardReplies(_address(), _card, CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        ReadFailed = read.IsError;
        if (read.IsError)
        {
            Status = CardLabels.NotRead(BoardText.Clean(read.Error.Message));
            Draw();
            Store();
            return;
        }

        _read = Seated(read.Value);
        if (_try.Arrived(_read, Draft) is { } arrived)
        {
            Arrived(arrived, CardLabels.Delivered);
        }

        Hold(_read);
        if (_try.Waits(_held, Draft) is { } waits)
        {
            Arrived(waits, note: null);
        }

        _aim.Shows(Aimed, Draft.Length > 0);
        DropStaleAsk();
        Show();
        Store();
        await Confirm(_read).ConfigureAwait(true);
    }

    // why: the ask for a second tap ends with what it says, when that agent is gone or the box was emptied
    private void DropStaleAsk() => Note = !_aim.AsksAgain && (Is(Note, CardLabels.TapAgain) || Is(Note, CardLabels.TapAgainUnseen)) ? null : Note;

    private static bool Is(string? word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);

    private void Show()
    {
        var place = Place;
        CanRelease = place.CanRelease;
        if (!Is(_askedRelease, place.Pending ?? string.Empty))
        {
            Ask(reply: null);
        }

        Question = place.Question;
        ShowsBox = Draft.Length > 0 || HasBox;
        Status = Seat.Status() ?? CardLabels.Status(place.State, ShowsBox, WasForAnother);
        ShowHistory();
        if (place.Said is { } said && !Is(said, _said))
        {
            (_said, _whole) = (said, false);
            ShowSaid();
        }

        OnChanged(nameof(CanSend));
    }

    private void ShowSaid()
    {
        var cut = !_whole && _said.Length > Short;
        LastMessage = _said.Length == 0 ? null : cut ? Cut(_said, Short) : _said;
        HasMore = cut;
    }

    // why: never half of a surrogate pair
    private static string Cut(string text, int length) => text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)].TrimEnd() + "…";

    // why: the same replies keep their drawing, so a read every few seconds moves nothing
    private void ShowHistory()
    {
        var lines = CardReplyLine.Of(_read?.Replies ?? [], _clock);
        if (!lines.SequenceEqual(History))
        {
            History = lines;
            OnChanged(nameof(HasHistory));
        }
    }

    private async Task Deliver()
    {
        if (!CanSend || _read?.Card is not { } card || Place.Destination is not { } target)
        {
            return;
        }

        if (IsForAnother)
        {
            AskAgain(target);
            return;
        }

        var text = Draft;
        var id = _try.For(text, target);
        var body = First(new CardReplyBody(id, text, card.Version, target, CardReplyTry.Accepts));
        (Note, IsSending) = (null, true);
        Store();
        try
        {
            var sent = await _api.ReplyToCard(_address(), _card, body, CancellationToken.None).ConfigureAwait(true);
            if (_try.Holds(id))
            {
                Settle(sent, id, text);
            }

            await Read().ConfigureAwait(true);
            if (!sent.IsError && Is(sent.Value.Outcome, "uncertain") && !CanRelease)
            {
                Note ??= CardLabels.Uncertain;
            }
        }
        finally
        {
            IsSending = false;
            Store();
        }
    }

    // why: the text was not typed for this agent, so one tap only takes it
    private void AskAgain(string target)
    {
        var why = WasForAnother ? CardLabels.TapAgain : CardLabels.TapAgainUnseen;
        _aim.Accept(target);
        Note = why;
        Status = CardLabels.Status(Place.State, ShowsBox, WasForAnother);
    }

    /// <summary>Whether a call ended without Sindri's own answer, so nobody knows what became of it.</summary>
    internal static bool IsLost(Error error) => error.Code.StartsWith("SND-UI-", StringComparison.Ordinal);

    private void Ask(string? reply) => (_askedRelease, AsksRelease) = (reply, reply is not null);

}
