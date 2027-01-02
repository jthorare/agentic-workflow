using System.Globalization;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>One question of a card's agent that waits for the Mate, and the owner's answer to it.</summary>
internal sealed class MateAskCardViewModel : ObservableObject
{
    /// <summary>The most characters an answer from the phone holds.</summary>
    internal const int MaxLength = 4000;

    private readonly MatePorts _ports;
    private readonly Action<MateAskCardViewModel> _answered;

    /// <summary>A question.</summary>
    /// <param name="ports">The computer.</param>
    /// <param name="ask">The question as read.</param>
    /// <param name="answered">Told once it is answered.</param>
    internal MateAskCardViewModel(MatePorts ports, MateAskView ask, Action<MateAskCardViewModel> answered)
    {
        (_ports, Id, _answered) = (ports, ask.Id, answered);
        Question = UntrustedText.Block(ask.Question);
        From = $"{VisibleText.Clean(ask.AskedBy)} · {PhoneTime.Of(ports.Clock).Past(ask.AskedAt)}";
        Send = new PhoneCommand(Answer);
    }

    /// <summary>Gets the question's id.</summary>
    internal string Id { get; }

    /// <summary>Gets the question.</summary>
    public string Question { get; }

    /// <summary>Gets who asked, and when.</summary>
    public string From { get; }

    /// <summary>Gets what sends the answer.</summary>
    public PhoneCommand Send { get; }

    /// <summary>Gets or sets the typed answer.</summary>
    public string Reply
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanSend));
            OnChanged(nameof(Note));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether the answer is on its way.</summary>
    public bool IsSending
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSend));
        }
    }

    /// <summary>Gets a value indicating whether somebody else answered it while an answer was typed here.</summary>
    public bool IsGone
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSend));
            OnChanged(nameof(Note));
        }
    }

    /// <summary>Gets a value indicating whether the answer can be sent.</summary>
    public bool CanSend => !IsSending && !IsGone && Reply.Trim().Length is > 0 and <= MaxLength;

    /// <summary>Gets what stands under the box, or null.</summary>
    public string? Note => this switch
    {
        { IsGone: true } => "This question is no longer open. Your text is kept until you leave.",
        { Reply: var reply } when reply.Trim().Length > MaxLength =>
            string.Create(CultureInfo.InvariantCulture, $"{reply.Trim().Length - MaxLength:N0} characters too long"),
        _ => Problem,
    };

    private string? Problem
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(Note));
        }
    }

    private async Task Answer()
    {
        if (!CanSend)
        {
            return;
        }

        Problem = null;
        IsSending = true;
        var sent = await _ports.Answer(Id, new AnswerMateAskBody(Reply.Trim()), CancellationToken.None).ConfigureAwait(true);
        IsSending = false;
        if (!sent.IsError)
        {
            _answered(this);
            return;
        }

        Problem = _ports.Mismatch(sent.Error, "questions to the Mate")
            ?? (string.Equals(sent.Error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal)
                ? $"No answer from {_ports.Computer}. Your text is kept. Try again."
                : "Couldn't send: " + UntrustedText.Line(sent.Error.Message));
    }
}
