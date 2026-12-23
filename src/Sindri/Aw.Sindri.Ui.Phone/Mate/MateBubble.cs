using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>One message in the chat. One of yours shows what became of it until the Mate's transcript holds it.</summary>
internal sealed class MateBubble : ObservableObject
{
    private readonly TimeProvider _clock;
    private DateTimeOffset _at;
    private string? _mark;

    /// <summary>A message of the transcript.</summary>
    /// <param name="message">The message.</param>
    /// <param name="clock">Knows the phone's time zone.</param>
    internal MateBubble(MateMessageView message, TimeProvider clock)
        : this(string.Equals(message.From, "you", StringComparison.Ordinal), UntrustedText.Block(message.Text), message.At, clock) => IsCut = message.Cut;

    private MateBubble(bool yours, string text, DateTimeOffset at, TimeProvider clock)
    {
        (IsYours, Text, _at, _clock) = (yours, text, at, clock);
        Links = MateChatWords.LinksIn(text);
        Retry = new PhoneCommand(static () => { });
    }

    public bool IsYours { get; }

    public string Text { get; }

    /// <summary>Gets a value indicating whether the start of a very long text is left out.</summary>
    public bool IsCut { get; }

    public IReadOnlyList<CardLink> Links { get; }

    public bool HasLinks => Links.Count > 0;

    /// <summary>Gets when it was said, and what became of it.</summary>
    public string Caption
    {
        get
        {
            var time = TimeZoneInfo.ConvertTime(_at, _clock.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
            return _mark is null ? time : $"{time} · {_mark}";
        }
    }

    /// <summary>Gets a value indicating whether a tap sends it again.</summary>
    public bool CanRetry { get; private set => Set(ref field, value); }

    /// <summary>Gets what sends it again.</summary>
    public PhoneCommand Retry { get; private init; }

    /// <summary>Gets the id it is sent under; null for a message of the transcript, and for one that Sindri refused.</summary>
    internal string? Id { get; set; }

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
        string.Equals(message.Text.Trim(), Text, StringComparison.Ordinal) || message.Text.Contains("[REDACTED", StringComparison.Ordinal);

    /// <summary>Says what became of it.</summary>
    /// <param name="mark">The words, or null for nothing.</param>
    /// <param name="canRetry">Whether it may be sent again.</param>
    internal void Say(string? mark, bool canRetry = false)
    {
        (_mark, CanRetry) = (mark, canRetry);
        OnChanged(nameof(Caption));
    }

    /// <summary>The transcript holds it.</summary>
    /// <param name="at">When it was said.</param>
    internal void Arrived(DateTimeOffset at)
    {
        _at = at;
        Say(mark: null);
    }
}
