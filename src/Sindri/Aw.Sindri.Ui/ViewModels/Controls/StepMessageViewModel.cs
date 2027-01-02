using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>What an ended agent said last, read once when asked for (issue 6762). The run page, the open card and an ended row of the Agents page share it. The agent's text is drawn as plain text: no Markdown and no links.</summary>
/// <param name="read">Asks Sindri for the message.</param>
internal sealed class StepMessageViewModel(Func<CancellationToken, Task<Result<StepMessageView>>> read) : ObservableObject
{
    /// <summary>The message, cleaned; empty while there is none.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>True when the message shows.</summary>
    public bool HasText => Text.Length > 0;

    /// <summary>What there is to say besides the message: it is being read, it was cut, or why there is none.</summary>
    public string NoteText { get; private set; } = string.Empty;

    /// <summary>True when the note shows.</summary>
    public bool HasNote => NoteText.Length > 0;

    /// <summary>The step's title, cleaned; empty before the answer.</summary>
    public string TitleText { get; private set; } = string.Empty;

    /// <summary>True when the title shows.</summary>
    public bool HasTitle => TitleText.Length > 0;

    /// <summary>True while the message is on its way.</summary>
    public bool IsReading { get; private set; }

    /// <summary>True when a press reads the message: it was not asked for, or the read failed.</summary>
    public bool CanLoad => !IsReading && !IsAnswered;

    /// <summary>The button's words.</summary>
    public string LoadText { get; private set; } = Labels.StepMessageShow;

    private bool IsAnswered { get; set; }

    /// <summary>False when Sindri answered that no agent step has ended, or that one still runs.</summary>
    internal bool HasEndedStep { get; private set; } = true;

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The heading over the message.</summary>
    public string HeadingText => Labels.StepMessageHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>Reads the message once. A failed read can be asked for again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer shows.</returns>
    internal async Task Load(CancellationToken cancellationToken)
    {
        if (!CanLoad)
        {
            return;
        }

        (IsReading, NoteText) = (true, Labels.StepMessageReading);
        Changed();
        var answer = await read(cancellationToken).ConfigureAwait(true);
        IsReading = false;
        if (answer.IsError)
        {
            (NoteText, LoadText) = (Labels.StepMessageFailed(answer.Error), Labels.WfTryAgain);
        }
        else
        {
            Show(answer.Value);
        }

        Changed();
    }

    private void Show(StepMessageView message)
    {
        IsAnswered = true;
        HasEndedStep = message.State is not ("running" or "none");
        TitleText = VisibleText.Clean(message.Title);
        Text = VisibleText.CleanLines(message.Text);
        NoteText = message.State switch
        {
            "said" when HasText => message.Cut ? Labels.StepMessageCut : string.Empty,
            "unrecorded" => Labels.StepMessageUnrecorded,
            "running" or "none" => Labels.StepMessageNone,
            _ => Labels.StepMessageMissing,
        };
    }

    private void Changed()
    {
        foreach (var name in (string[])[nameof(Text), nameof(HasText), nameof(NoteText), nameof(HasNote), nameof(TitleText), nameof(HasTitle), nameof(IsReading), nameof(CanLoad), nameof(LoadText)])
        {
            OnChanged(name);
        }
    }
}
