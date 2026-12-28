namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The card's Start button (<see cref="BoardCardViewModel"/>, continued): one press asks for one agent and says what became of it (issue 6086).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>What Sindri said to the last Start that it took; empty before one, after a refusal and once the panel leaves the card.</summary>
    public string StartResult
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(StartLine));
            OnChanged(nameof(HasStartLine));
            OnChanged(nameof(HasStartResult));
            OnChanged(nameof(CanRunPrimaryQuickAction));
        }
    } = string.Empty;

    /// <summary>True once Sindri took a Start.</summary>
    public bool HasStartResult => StartResult.Length > 0;

    /// <summary>The panel's line about Start: that the agent is starting, or what became of it.</summary>
    public string StartLine => IsStarting ? Labels.BoardStartingAgent : StartResult;

    /// <summary>True when there is a line about Start.</summary>
    public bool HasStartLine => StartLine.Length > 0;

    /// <summary>False while a Start call, or the reads after it, still run: a press then does nothing.</summary>
    public bool CanStart
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(CanRunPrimaryQuickAction));
        }
    } = true;

    /// <summary>Says that the request was taken back; Start stays.</summary>
    internal void SayStartCancelled() => NoteText = _startNote = Labels.CardStartCancelled;

    // the note of the last press, so only that one is dropped with the card or its seat
    private string? _startNote;

    /// <summary>Takes the note of the last press away; a newer note of another action stays.</summary>
    internal void DropStartNote()
    {
        if (string.Equals(NoteText, _startNote, StringComparison.Ordinal))
        {
            NoteText = string.Empty;
        }

        _startNote = null;
    }

    /// <summary>Clears the transient starting indicator before post-start metrics recompute.</summary>
    internal void FinishStarting() => IsStarting = false;

    /// <summary>Asks for an agent on this card; a second press while the first is in flight does nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="resumes">Whether the person pressed Resume, so a failure says that.</param>
    /// <param name="say">What goes with the start; empty for a plain Start.</param>
    /// <param name="agent">The agent picked in the Add card form, or null.</param>
    /// <returns>A task that ends when the start call finishes.</returns>
    internal async Task Start(CancellationToken cancellationToken, bool resumes = false, string say = "", string? agent = null)
    {
        if (!CanStart || !IsDraggable || _ports.StartCard is null)
        {
            return;
        }

        CanStart = false;
        IsStarting = true;
        try
        {
            NoteText = string.Empty;
            StartResult = string.Empty;
            if (await _ports.StartCard(this, new CardStartAsk(say, agent), cancellationToken).ConfigureAwait(true) is { } failed)
            {
                NoteText = _startNote = Labels.CardStartFailed(failed, resumes);
            }
        }
        finally
        {
            CanStart = true;
            IsStarting = false;
        }
    }
}
