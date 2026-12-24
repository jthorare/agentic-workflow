using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The question a waiting step asks (<see cref="NodeRunViewModel"/>, continued): one button per choice, a text box when it takes any text, or both (issue 5813).</summary>
internal sealed partial class NodeRunViewModel
{
    private readonly Func<NodeRunViewModel, string, CancellationToken, Task>? _answer;

    /// <summary>The question as served, or null.</summary>
    internal StepQuestionView? Question { get; }

    /// <summary>True on a step that waits for an answer.</summary>
    public bool HasQuestion => Question is not null;

    /// <summary>Which step waits, over its question where the run page shows it.</summary>
    public string QuestionHeading => Labels.WfQuestionHeading(HasTitle ? $"{Node}, {TitleText}" : Node);

    /// <summary>The question.</summary>
    public string QuestionText => BoardText.CleanLines(Question?.Question ?? string.Empty);

    /// <summary>What was seen that led to it.</summary>
    public string ObservedText => BoardText.CleanLines(Question?.Observed ?? string.Empty);

    /// <summary>True when there is something seen to show.</summary>
    public bool HasObserved => ObservedText.Length > 0;

    /// <summary>One per answer the question takes; empty when it takes any text.</summary>
    public IReadOnlyList<CardReplyChoice> Choices => Question is { Choices: { } choices } question
        ? [.. choices.Select(c => new CardReplyChoice(c, BoardText.Clean(c), string.Equals(c, question.Recommended, StringComparison.Ordinal), !IsAnswering))]
        : [];

    /// <summary>True when the answer may be typed: the question names no choices, or takes a typed answer beside them.</summary>
    public bool TakesText => Question is { } question && (question.FreeText || question.Choices is not { Count: > 0 });

    /// <summary>The typed answer.</summary>
    public string AnswerDraft { get; set { Set(ref field, value); OnChanged(nameof(CanSendAnswer)); } } = string.Empty;

    /// <summary>True while an answer is on the way; a second press does nothing.</summary>
    public bool IsAnswering { get; internal set { Set(ref field, value); OnChanged(nameof(Choices)); OnChanged(nameof(CanSendAnswer)); } }

    /// <summary>True when the typed answer can be sent.</summary>
    public bool CanSendAnswer => !IsAnswering && !string.IsNullOrWhiteSpace(AnswerDraft);

    /// <summary>Answers with a choice, or the typed text.</summary>
    /// <param name="value">The choice or the text.</param>
    /// <param name="cancellationToken">Cancels the call and the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task Answer(string value, CancellationToken cancellationToken) => _answer?.Invoke(this, value, cancellationToken) ?? Task.CompletedTask;
}
