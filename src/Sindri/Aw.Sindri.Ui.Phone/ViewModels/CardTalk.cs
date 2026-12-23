using System.Globalization;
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
internal sealed class CardTalk : ObservableObject
{
    // About eight lines on the closed phone.
    private const int Short = 320;
    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly string _card;
    private readonly TimeProvider _clock;
    private CardReplyDetailView? _read;
    private (string Id, string Text)? _tried;
    private string? _askedRelease;
    private string _said = string.Empty;
    private int _generation;
    private bool _whole;

    /// <summary>The talk of one stored card.</summary>
    /// <param name="api">Sindri.</param>
    /// <param name="address">Where it answers.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="clock">Tells which replies are from today.</param>
    internal CardTalk(ISindriApi api, Func<Uri> address, string card, TimeProvider clock)
    {
        (_api, _address, _card, _clock) = (api, address, card, clock);
        Send = new PhoneCommand(Deliver);
        AskRelease = new PhoneCommand(() => Ask(State?.PendingReplyId));
        KeepWaiting = new PhoneCommand(() => Ask(reply: null));
        Release = new PhoneCommand(Free);
        ShowAll = new PhoneCommand(() =>
        {
            _whole = true;
            ShowSaid();
        });
    }

    /// <summary>Gets or sets the text being typed.</summary>
    public string Draft
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            // The last reply arrived: its line goes once the next one is typed. Anything that went wrong stays.
            Note = Draft.Length > 0 && (Is(Note, CardLabels.Delivered) || Is(Note, CardLabels.Sent)) ? null : Note;
            OnChanged(nameof(CanSend));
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

    /// <summary>Gets what became of the last send or release, or null.</summary>
    public string? Note { get; private set => Set(ref field, value); }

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
    public bool CanSend => !IsSending && TakesText && !string.IsNullOrWhiteSpace(Draft);

    /// <summary>Gets a value indicating whether a send of unknown fate holds the agent.</summary>
    public bool CanRelease { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the page asks if the person is sure.</summary>
    public bool AsksRelease { get; private set => Set(ref field, value); }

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

    private CardReplyStateView? State => _read?.Reply;

    private bool IsReady => Is(State?.Availability, "ready");

    private bool TakesText => IsReady && !Is(State?.Route, "question");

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

        if (read.IsError)
        {
            Status = CardLabels.NotRead(BoardText.Clean(read.Error.Message));
            return;
        }

        _read = read.Value;
        Settled();
        Show();
    }

    private static bool Is(string? word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);

    // why: Clean folds every line break into a space, so it runs on each line and the text keeps its lines
    private static string Clean(string? text) => string.Join('\n', (text ?? string.Empty).Split('\n').Select(BoardText.Clean)).Trim();

    private void Show()
    {
        CanRelease = Is(State?.Availability, "uncertain") && State?.PendingReplyId is not null;
        if (!Is(_askedRelease, State?.PendingReplyId ?? string.Empty))
        {
            Ask(reply: null);
        }

        Question = IsReady && Is(State?.Route, "question") && BoardText.Clean(State?.Question) is { Length: > 0 } asked ? asked : null;
        ShowsBox = Draft.Length > 0 || (!Is(State?.Route, "question") && !Is(State?.Availability, "unavailable"));
        Status = Words();
        ShowHistory();
        // why: Sindri sends no message while a reply is under way, and that is when a person needs it
        if (!Is(State?.Availability, "busy") && !Is(State?.Availability, "uncertain") && Clean(State?.LastMessage) is var said && !Is(said, _said))
        {
            (_said, _whole) = (said, false);
            ShowSaid();
        }

        OnChanged(nameof(CanSend));
    }

    private void ShowSaid()
    {
        var cut = !_whole && _said.Length > Short;
        LastMessage = _said.Length == 0 ? null : cut ? _said[..(char.IsHighSurrogate(_said[Short - 1]) ? Short - 1 : Short)].TrimEnd() + "…" : _said;
        HasMore = cut;
    }

    // why: the same replies keep their drawing, so a read every few seconds moves nothing
    private void ShowHistory()
    {
        List<CardReplyLine> lines = [.. (_read?.Replies ?? []).Reverse().Select(r => new CardReplyLine(Head(r), Clean(r.Text)))];
        if (!lines.SequenceEqual(History))
        {
            History = lines;
            OnChanged(nameof(HasHistory));
        }
    }

    private string Head(CardReplyRowView reply)
    {
        var at = TimeZoneInfo.ConvertTime(reply.At, _clock.LocalTimeZone);
        var when = at.ToString(at.Date == _clock.GetLocalNow().Date ? "HH:mm" : "d MMM, HH:mm", CultureInfo.InvariantCulture);
        return $"{(reply.Caller.StartsWith("human", StringComparison.Ordinal) ? "You" : BoardText.Clean(reply.Caller))} · {when}";
    }

    private string Words() => State switch
    {
        null => CardLabels.Checking,
        { Availability: "ready", Route: "question" } => ShowsBox ? CardLabels.AsksNow : string.Empty,
        { Availability: "ready" } => CardLabels.ToTerminal,
        { Availability: "busy" } => CardLabels.Busy,
        { Availability: "uncertain" } => CardLabels.Uncertain,
        var state => BoardText.Clean(state.Reason ?? "This card has no agent to reply to."),
    };

    private async Task Deliver()
    {
        if (!CanSend || _read is not { Card: { } version, Reply.Target: { } target })
        {
            return;
        }

        var text = Draft;
        var tried = _tried is { } earlier && Is(earlier.Text, text) ? earlier : (Id: Guid.NewGuid().ToString("D"), Text: text);
        (_tried, Note, IsSending) = (tried, null, true);
        try
        {
            var sent = await _api.ReplyToCard(_address(), _card, new CardReplyBody(tried.Id, text, version.Version, target), CancellationToken.None).ConfigureAwait(true);
            Settle(sent, text);
            await Read().ConfigureAwait(true);
            if (!sent.IsError && Is(sent.Value.Outcome, "uncertain") && !CanRelease)
            {
                Note ??= CardLabels.Uncertain;
            }
        }
        finally
        {
            IsSending = false;
        }
    }

    private void Settle(Result<CardReplyResult> sent, string text)
    {
        if (sent.IsError)
        {
            // The server's own refusal means that nothing was sent under this id. Without its answer nobody knows, so the text keeps its id.
            Note = IsLost(sent.Error) ? CardLabels.NoAnswer : BoardText.Clean(sent.Error.Message);
            _tried = IsLost(sent.Error) ? _tried : null;
        }
        else if (Is(sent.Value.Outcome, "delivered") || Is(sent.Value.Outcome, "sent"))
        {
            Arrived(text, Is(sent.Value.Outcome, "sent") ? CardLabels.Sent : CardLabels.Delivered);
        }
    }

    // A reply whose answer got lost shows up in the history once it arrived.
    private void Settled()
    {
        if (_tried is { } tried && (_read?.Replies ?? []).Any(r => Is(r.ReplyId, tried.Id)))
        {
            Arrived(tried.Text, CardLabels.Delivered);
        }
    }

    // What was typed since is another reply, and stays.
    private void Arrived(string text, string note)
    {
        (_tried, Note) = (null, note);
        Draft = Is(Draft, text) ? string.Empty : Draft;
    }

    /// <summary>Whether a call ended without Sindri's own answer, so nobody knows what became of it.</summary>
    /// <param name="error">The error.</param>
    /// <returns>True when it did.</returns>
    internal static bool IsLost(Error error) => error.Code.StartsWith("SND-UI-", StringComparison.Ordinal);

    private void Ask(string? reply) => (_askedRelease, AsksRelease) = (reply, reply is not null);

    private async Task Free()
    {
        if (_askedRelease is not { } reply)
        {
            return;
        }

        var freed = await _api.ReleaseCardReply(_address(), _card, new CardReplyReleaseBody(reply), CancellationToken.None).ConfigureAwait(true);
        Ask(reply: null);
        if (freed.IsError)
        {
            Note = IsLost(freed.Error) ? CardLabels.ReleaseNoAnswer : BoardText.Clean(freed.Error.Message);
        }
        else
        {
            // Sindri takes a released text only under a new id.
            (_tried, Note) = (_tried is { } tried && !Is(tried.Id, reply) ? tried : null, CardLabels.Released);
        }

        await Read().ConfigureAwait(true);
    }
}
