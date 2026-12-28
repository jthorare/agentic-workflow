using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): an ended agent step's last message (issue 6762).</summary>
internal static partial class Labels
{
    /// <summary>The heading over the message on the run page.</summary>
    internal const string StepMessageHeading = "Its last message";

    /// <summary>The card's button that opens the message.</summary>
    internal const string StepMessageOpen = "Last message";

    /// <summary>The button that reads one step's message.</summary>
    internal const string StepMessageShow = "Show its last message";

    /// <summary>While the message is read.</summary>
    internal const string StepMessageReading = "Reading its last message…";

    /// <summary>Sindri knows the conversation and found no message in it.</summary>
    internal const string StepMessageMissing = "No message found. The agent wrote none, or its conversation is no longer on this computer.";

    /// <summary>Sindri does not know which conversation the step had.</summary>
    internal const string StepMessageUnrecorded = "Sindri did not record which conversation this agent had, so its last message can't be shown here.";

    /// <summary>No agent step of the run has ended.</summary>
    internal const string StepMessageNone = "No agent step of this run has ended yet.";

    /// <summary>Over a message whose start was cut.</summary>
    internal const string StepMessageCut = "Only the end is shown.";

    /// <summary>The message could not be read.</summary>
    /// <param name="error">What Sindri said.</param>
    /// <returns>The sentence.</returns>
    internal static string StepMessageFailed(Error error) => "Couldn't read its last message just now. " + InstanceRefused(error);
}
