using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>One message in the chat. One of yours shows what became of it until the Mate's transcript holds it.</summary>
internal sealed class MateBubble : ObservableObject
{
    private readonly TimeProvider _clock;
    private const string Hidden = "[REDACTED";

    // why: a text is laid out whole, also the part below the screen, and a few very long ones make the chat slow to open
    private const int Longest = 2000;

    private DateTimeOffset _at;

    /// <summary>A message of the transcript.</summary>
    /// <param name="message">The message.</param>
    /// <param name="clock">Knows the phone's time zone.</param>
    internal MateBubble(MateMessageView message, TimeProvider clock)
        : this(string.Equals(message.From, "you", StringComparison.Ordinal), UntrustedText.Block(message.Text), message.At, clock)
    {
        IsCut = message.Cut;
    }

    private MateBubble(bool yours, string text, DateTimeOffset at, TimeProvider clock)
    {
        (IsYours, Text, _at, _clock) = (yours, text, at, clock);
        Links = MateChatWords.LinksIn(text);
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

    /// <summary>Gets when it was sent last.</summary>
    internal DateTimeOffset Tried { get; private set; }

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
    /// <returns>The bubble.</returns>
    internal static MateBubble Mine(string id, string text, TimeProvider clock, Func<MateBubble, Task> retry)
    {
        MateBubble? made = null;
        made = new MateBubble(yours: true, text, clock.GetUtcNow(), clock) { Id = id, Retry = new PhoneCommand(() => made is { } bubble ? retry(bubble) : Task.CompletedTask) };
        return made;
    }

    /// <summary>Whether this is the bubble of a message in the transcript. A text with a secret comes back without it.</summary>
    /// <param name="message">The message.</param>
    /// <returns>True when it is.</returns>
    internal bool Is(MateMessageView message) =>
        message.Text.Trim() is var said && (string.Equals(said, Text, StringComparison.Ordinal) || (said.Contains(Hidden, StringComparison.Ordinal) && IsWithout(said)));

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
    internal void Say(string? mark, bool canRetry = false)
    {
        (Caption, CanRetry) = (Told(mark), canRetry);
        IsDoubtful = string.Equals(mark, MateChatWords.Lost, StringComparison.Ordinal) || string.Equals(mark, MateChatWords.LookThere, StringComparison.Ordinal);
        IsRefused = mark?.StartsWith(MateChatWords.NotSent, StringComparison.Ordinal) == true;
        Tried = string.Equals(mark, MateChatWords.Sending, StringComparison.Ordinal) ? _clock.GetUtcNow() : Tried;
    }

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
