namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The open question of the card's run, answered on the card (<see cref="BoardCardViewModel"/>, continued; issue 6351).</summary>
internal sealed partial class BoardCardViewModel
{
    private CardOpenQuestion? _question;
    private CardOpenQuestion? _answered;

    /// <summary>The whole question the buttons answer: the card's own line is cut short.</summary>
    public string AnswerQuestionText { get; private set; } = string.Empty;

    /// <summary>What was seen that led to the question, or empty.</summary>
    public string AnswerObservedText { get; private set; } = string.Empty;

    /// <summary>True when something seen is shown over the buttons.</summary>
    public bool HasAnswerObserved => AnswerObservedText.Length > 0;

    /// <summary>One button per choice of the open question.</summary>
    public IReadOnlyList<CardReplyChoice> AnswerChoices { get; private set; } = [];

    /// <summary>True when the card offers its open question's choices.</summary>
    public bool HasAnswerChoices => HasWaitingQuestion && _question is { } open && string.Equals(open.Run, LatestRunId, StringComparison.Ordinal) && open != _answered;

    /// <summary>The note that goes with the answer.</summary>
    public string AnswerNote
    {
        get;
        set
        {
            field = value;
            OnChanged(nameof(AnswerNote));
        }
    } = string.Empty;

    /// <summary>Why the last answer was refused, or empty.</summary>
    public string AnswerErrorText { get; private set; } = string.Empty;

    /// <summary>True when the last answer was refused.</summary>
    public bool HasAnswerError => AnswerErrorText.Length > 0;

    /// <summary>False while an answer is on its way.</summary>
    public bool CanAnswer { get; private set; } = true;

    /// <summary>The drawing of the card its question was last read for.</summary>
    internal string? QuestionReadFor { get; set; }

    /// <summary>True while the card offers this run's question itself, and after it was answered there.</summary>
    /// <param name="run">The run, or null.</param>
    /// <returns>Whether the card asks it.</returns>
    internal bool AsksOnFace(string? run) => _question is { } open && string.Equals(open.Run, run, StringComparison.Ordinal)
        && (open == _answered || HasAnswerChoices);

    /// <summary>Takes the question the run serves, or none. Another step's question drops the note and the refusal; the same step asking again keeps them.</summary>
    /// <param name="question">The open question.</param>
    /// <param name="choices">Its choices.</param>
    /// <param name="text">The question as served.</param>
    /// <param name="observed">What was seen, as served.</param>
    internal void ShowQuestion(CardOpenQuestion? question, IReadOnlyList<CardReplyChoice> choices, string? text, string? observed)
    {
        if (question != _question)
        {
            if (question is null || _question is null || question with { Ask = _question.Ask } != _question)
            {
                (AnswerNote, AnswerErrorText) = (string.Empty, string.Empty);
            }

            _question = question;
            AnswerChoices = choices;   // why: kept while the question is the same, so its buttons keep the focus
            (AnswerQuestionText, AnswerObservedText) = (BoardStopReason.Redact(text), BoardStopReason.Redact(observed));
        }

        RaiseQuestion();
    }

    /// <summary>Says again what the question shows, after the card was drawn anew.</summary>
    internal void RaiseQuestion()
    {
        OnChanged(nameof(AnswerChoices));
        OnChanged(nameof(HasAnswerChoices));
        OnChanged(nameof(HasCardStopReason));
        OnChanged(nameof(AnswerQuestionText));
        OnChanged(nameof(AnswerObservedText));
        OnChanged(nameof(HasAnswerObserved));
        OnChanged(nameof(AnswerErrorText));
        OnChanged(nameof(HasAnswerError));
        OnChanged(nameof(CanAnswer));
    }

    /// <summary>Sends one choice with the note, once. Sindri starts whatever runs next.</summary>
    /// <param name="choice">The pressed choice.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when Sindri answered.</returns>
    internal async Task AnswerAsync(CardReplyChoice choice, CancellationToken cancellationToken)
    {
        if (!CanAnswer || !HasAnswerChoices || _question is not { } question || _ports.AnswerQuestion is not { } send)
        {
            return;
        }

        var note = string.IsNullOrWhiteSpace(AnswerNote) ? null : AnswerNote;
        (CanAnswer, AnswerErrorText) = (false, string.Empty);
        RaiseQuestion();
        var refused = await send(question, choice.Value, note, cancellationToken).ConfigureAwait(true);
        CanAnswer = true;
        if (refused is null)
        {
            _answered = question;   // the card may still show the waiting run for a moment
            AnswerNote = string.Empty;
        }
        else if (question == _question)
        {
            AnswerErrorText = BoardText.Clean(refused.Message);
        }

        RaiseQuestion();
        _ports.QuestionAnswered?.Invoke(this);
    }
}
