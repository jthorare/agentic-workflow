using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>One message in the chat. One of yours shows what became of it until the transcript holds it.</summary>
internal sealed class ChatBubble : ObservableObject
{
    private readonly TimeProvider _clock;
    private const string Hidden = "[REDACTED";

    // why: a text is laid out whole, also the part below the screen, and a few very long ones make the chat slow to open
    private const int Longest = 2000;

    // why: only for what was kept without a place. The computer's clock and the phone's may differ by much more than this
    internal static readonly TimeSpan Skew = TimeSpan.FromSeconds(10);

    // a delivered message whose line takes longer may be taken away
    private static readonly TimeSpan _late = TimeSpan.FromMinutes(1);

    private DateTimeOffset _at;
    private string? _mark;
    private bool _givenUp;
    private bool _shut;

    // why: a message kept without a place is matched against history, where the same words may stand from long before
    private DateTimeOffset _since = DateTimeOffset.MinValue;

    /// <summary>A message of the transcript.</summary>
    /// <param name="message">The message.</param>
    /// <param name="clock">Knows the phone's time zone.</param>
    internal ChatBubble(MateMessageView message, TimeProvider clock)
        : this(string.Equals(message.From, "you", StringComparison.Ordinal), UntrustedText.Block(message.Text), message.At, clock)
    {
        IsCut = message.Cut;
    }

    private ChatBubble(bool yours, string text, DateTimeOffset at, TimeProvider clock)
    {
        (IsYours, Text, _at, _clock) = (yours, text, at, clock);
        Links = ChatWords.LinksIn(text);
        Caption = Told(mark: null);
        Retry = new PhoneCommand(static () => { });
        IsLong = text.Length > Longest;
        ShowAll = new PhoneCommand(Unfold);
    }

    public bool IsYours { get; }

    public string Text { get; }

    /// <summary>Gets the text on the screen: the start of a very long one, until a tap.</summary>
    public string Shown => IsLong ? Text[..(char.IsHighSurrogate(Text[Longest - 1]) ? Longest - 1 : Longest)] + "…" : Text;

    /// <summary>Gets a value indicating whether only the start shows.</summary>
    public bool IsLong { get; private set => Set(ref field, value); }

    /// <summary>Gets what shows the rest.</summary>
    public PhoneCommand ShowAll { get; }

    /// <summary>Gets a value indicating whether the start of a very long text is left out.</summary>
    public bool IsCut { get; }

    public IReadOnlyList<CardLink> Links { get; }

    public bool HasLinks => Links.Count > 0;

    /// <summary>Gets what stands under a link of this message that didn't open.</summary>
    public LinkNote Link { get; } = new();

    /// <summary>Gets when it was said, and what became of it.</summary>
    public string Caption { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether it may not have arrived.</summary>
    public bool IsDoubtful { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether Sindri refused it, so nothing was typed.</summary>
    public bool IsRefused { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether a tap sends it again.</summary>
    public bool CanRetry { get; private set => Set(ref field, value); }

    /// <summary>Gets what sends it again.</summary>
    public PhoneCommand Retry { get; private init; }

    /// <summary>
    /// Gets a value indicating whether a tap takes it away: the computer can't tell whether it is there, it is unsettled where nothing can be sent, or it was
    /// delivered and its line has not come for a minute.
    /// </summary>
    public bool CanDismiss { get; private set => Set(ref field, value); }

    /// <summary>Gets what takes it away.</summary>
    public PhoneCommand Dismiss { get; private init; } = new(static () => { });

    /// <summary>Gets when it was sent first, by the phone's clock.</summary>
    internal DateTimeOffset Tried { get; private set; }

    /// <summary>
    /// Gets or sets the place of the last message the transcript held at the first try: only a later one can be this. A place is the computer's, so the phone's
    /// clock takes no part. Null for one that was kept without it.
    /// </summary>
    internal long? After { get; set; }

    /// <summary>Gets when it was sent last: an answer is due for a while after that.</summary>
    internal DateTimeOffset LastTried { get; private set; }

    /// <summary>Gets a value indicating whether nobody knows yet that it arrived.</summary>
    internal bool IsUnsettled => CanRetry || IsDoubtful || IsRefused || string.Equals(_mark, ChatWords.Sending, StringComparison.Ordinal);

    /// <summary>Gets a value indicating whether Sindri said that it typed it.</summary>
    internal bool IsDelivered => string.Equals(_mark, ChatWords.Sent, StringComparison.Ordinal);

    /// <summary>Gets the id it is sent under; null for a message of the transcript, and for one that Sindri refused.</summary>
    internal string? Id { get; set; }

    /// <summary>An id to send under. It starts with its time, and Sindri refuses one that is older than all it remembers.</summary>
    /// <param name="clock">Tells the time.</param>
    /// <returns>The id.</returns>
    internal static string NewId(TimeProvider clock) => Guid.CreateVersion7(clock.GetUtcNow()).ToString("D");

    /// <summary>A message of yours that is on its way.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="text">The text.</param>
    /// <param name="clock">Tells when it was sent.</param>
    /// <param name="retry">Sends it again.</param>
    /// <param name="dismiss">Takes it away.</param>
    /// <returns>The bubble.</returns>
    internal static ChatBubble Mine(string id, string text, TimeProvider clock, Func<ChatBubble, Task> retry, Action<ChatBubble>? dismiss = null)
    {
        ChatBubble? made = null;
        made = new ChatBubble(yours: true, text, clock.GetUtcNow(), clock)
        {
            Id = id,
            Retry = new PhoneCommand(() => made is { } bubble ? retry(bubble) : Task.CompletedTask),
            Dismiss = new PhoneCommand(() =>
            {
                if (made is { } bubble)
                {
                    dismiss?.Invoke(bubble);
                }
            }),
        };
        return made;
    }

    /// <summary>A message of yours from before the app ended. One that was on its way then may have arrived.</summary>
    /// <param name="kept">What was kept of it.</param>
    /// <param name="clock">Knows the time.</param>
    /// <param name="retry">Sends it again.</param>
    /// <param name="dismiss">Takes it away.</param>
    /// <param name="subject">What is special about the other side.</param>
    /// <returns>The bubble.</returns>
    internal static ChatBubble Kept(KeptMessage kept, TimeProvider clock, Func<ChatBubble, Task> retry, Action<ChatBubble> dismiss, ChatSubject subject)
    {
        var bubble = Mine(kept.Id ?? string.Empty, kept.Text, clock, retry, dismiss);
        (bubble.Id, bubble.Tried, bubble.LastTried, bubble._at) = (kept.Id, kept.Tried, kept.Tried, kept.Tried);
        (bubble.After, bubble._since) = (kept.After, kept.Tried - Skew);
        var mark = kept.Mark is null || string.Equals(kept.Mark, ChatWords.Sending, StringComparison.Ordinal) ? subject.Lost : kept.Mark;
        // why: a delivered one is only waited for, so it must not come back as one in doubt
        var doubtful = kept.Id is not null && !string.Equals(mark, ChatWords.Sent, StringComparison.Ordinal);
        bubble.Say(mark, kept.CanRetry || kept.Mark is null || string.Equals(kept.Mark, ChatWords.Sending, StringComparison.Ordinal), doubtful);
        // why: this mark is only said of one that the computer can't tell about, or whose id is too old
        bubble._givenUp = kept.GivenUp || string.Equals(mark, subject.LookThere, StringComparison.Ordinal);
        bubble.Offer();
        return bubble;
    }

    /// <summary>What to keep of it.</summary>
    /// <returns>The record.</returns>
    internal KeptMessage ToKeep() => new(Id, Text, Tried, _mark, CanRetry, _givenUp, After);

    /// <summary>
    /// Whether a message of the transcript can be this one. A text with a secret comes back without it. A refused one has no id and was never typed, so
    /// none can.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>True when it is.</returns>
    internal bool Is(MateMessageView message) =>
        Id is not null && (After is { } after ? message.Seq > after : message.At >= _since) && message.Text.Trim() is var said && (string.Equals(said, Text, StringComparison.Ordinal) || (said.Contains(Hidden, StringComparison.Ordinal) && IsWithout(said)));

    // Whether a scrubbed text is this one: what stands around the places that were taken out is in this text, in the same order.
    private bool IsWithout(string scrubbed)
    {
        var at = 0;
        var pieces = scrubbed.Split(Hidden);
        for (var i = 0; i < pieces.Length; i++)
        {
            // each piece after the first begins with the rest of the mark, such as ":token]"
            var piece = i == 0 ? pieces[i] : pieces[i][(pieces[i].IndexOf(']', StringComparison.Ordinal) + 1)..];
            var found = i == pieces.Length - 1 ? Text.Length - piece.Length : Text.IndexOf(piece, at, StringComparison.Ordinal);
            if (found < at || (i == 0 && found > 0) || !Text.AsSpan(found).StartsWith(piece, StringComparison.Ordinal))
            {
                return false;
            }

            at = found + piece.Length;
        }

        return true;
    }

    /// <summary>Says what became of it.</summary>
    /// <param name="mark">The words, or null for nothing.</param>
    /// <param name="canRetry">Whether it may be sent again.</param>
    /// <param name="doubtful">Whether nobody can say that it is there.</param>
    internal void Say(string? mark, bool canRetry = false, bool doubtful = false)
    {
        (_mark, Caption, CanRetry) = (mark, Told(mark), canRetry);
        IsDoubtful = doubtful;
        // why: a try on its way, or one more that says nothing, doesn't take back that the computer can't tell
        _givenUp &= doubtful || string.Equals(mark, ChatWords.Sending, StringComparison.Ordinal);
        IsRefused = mark?.StartsWith(ChatWords.NotSent, StringComparison.Ordinal) == true;
        Offer();
        if (string.Equals(mark, ChatWords.Sending, StringComparison.Ordinal))
        {
            LastTried = _clock.GetUtcNow();
            Tried = Tried == default ? LastTried : Tried;
        }
    }

    /// <summary>Says that it may be there and that sending it again from here tells no more, so a tap may take it away.</summary>
    /// <param name="mark">The words.</param>
    /// <param name="canRetry">Whether it may still be sent again.</param>
    internal void GiveUp(string mark, bool canRetry = false)
    {
        Say(mark, canRetry, doubtful: true);
        _givenUp = true;
        Offer();
    }

    /// <summary>Says whether nothing can be sent from here now.</summary>
    /// <param name="shut">True while it can't.</param>
    internal void Shut(bool shut)
    {
        _shut = shut;
        Offer();
    }

    /// <summary>Looks again at whether a tap takes it away; time alone can change that.</summary>
    internal void Offer() => CanDismiss = (IsDoubtful && _givenUp) || (_shut && (IsDoubtful || CanRetry)) || (IsDelivered && _clock.GetUtcNow() - LastTried >= _late);

    /// <summary>The transcript holds it.</summary>
    /// <param name="at">When it was said.</param>
    internal void Arrived(DateTimeOffset at)
    {
        _at = at;
        Say(mark: null);
    }

    private void Unfold()
    {
        IsLong = false;
        OnChanged(nameof(Shown));
    }

    private string Told(string? mark)
    {
        var time = TimeZoneInfo.ConvertTime(_at, _clock.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
        return mark is null ? time : $"{time} · {mark}";
    }
}
