namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the card's agent step said last (<see cref="BoardCardViewModel"/>, continued; issue 6762).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The message of the run's agent step that ended last; null while an agent step runs and when none ended.</summary>
    public StepMessageViewModel? LastMessage { get; internal set { Set(ref field, value); OnChanged(nameof(HasLastMessage)); } }

    /// <summary>True when the card offers the message.</summary>
    public bool HasLastMessage => LastMessage is not null;

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The button's words.</summary>
    public string LastMessageText => Labels.StepMessageOpen;
#pragma warning restore CA1822, MA0041
}
