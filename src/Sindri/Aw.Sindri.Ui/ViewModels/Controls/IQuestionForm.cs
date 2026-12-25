using System.Windows.Input;

namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>What the question form binds to (W10): a question with numbered answers, own words and "Later". W20 puts the same form on three more pages.</summary>
internal interface IQuestionForm
{
    /// <summary>The question.</summary>
    string Question { get; }

    /// <summary>The answers, in the order of the keys 1 to 9.</summary>
    IReadOnlyList<QuestionChoice> Choices { get; }

    /// <summary>What happens after the answer.</summary>
    string? Next { get; }

    /// <summary>The person's own words.</summary>
    string OwnWords { get; set; }

    /// <summary>Sends the answer; its parameter is the choice's id, or null to send the own words alone.</summary>
    ICommand Answer { get; }

    /// <summary>Leaves the question open for later.</summary>
    ICommand Later { get; }
}
