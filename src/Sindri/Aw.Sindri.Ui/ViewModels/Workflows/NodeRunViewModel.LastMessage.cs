using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One execution of one node (<see cref="NodeRunViewModel"/>, continued): what its agent said last (issue 6762).</summary>
internal sealed partial class NodeRunViewModel
{
    /// <summary>The agent's last message on an agent step that has ended; null on any other step and while the agent works.</summary>
    public StepMessageViewModel? LastMessage { get; internal set { Set(ref field, value); OnChanged(nameof(HasLastMessage)); } }

    /// <summary>True when the step ran and is over.</summary>
    internal bool HasEnded { get; }

    /// <summary>True when the block shows.</summary>
    public bool HasLastMessage => LastMessage is not null;
}
