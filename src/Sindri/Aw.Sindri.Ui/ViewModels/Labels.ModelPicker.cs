namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the model picker (issue 5696).</summary>
internal static partial class Labels
{
    /// <summary>What a press on the button does, after the whole name, which the button may cut.</summary>
    internal static string PickerTip(string who) => $"{who}. Pick another agent";

    /// <summary>Why the button is off while a workflow step's agent is on the card.</summary>
    internal const string PickerStepLocked = "A running step can't be switched yet";

    /// <summary>The button when nobody knows which agent it is.</summary>
    internal const string PickerUnknownAgent = "Agent";

    /// <summary>While the agents are read.</summary>
    internal const string PickerReading = "Reading the agents…";

    /// <summary>When Sindri offers no agent.</summary>
    internal const string PickerNone = "Sindri knows no agent on this computer.";

    /// <summary>Before the words of a read that failed.</summary>
    internal static string PickerFailed(string why) => $"Couldn't read the agents. {why}";

    /// <summary>Why no other agent can be picked while one switch is on its way.</summary>
    internal static string PickerSwitching(string agent) => $"Switching to {agent}…";

    /// <summary>The models of an agent, which can't be picked yet.</summary>
    internal static string PickerModels(string names) => $"Models: {names}";

    /// <summary>The button's accessible name.</summary>
    internal static string PickerName(string who) => $"Agent: {who}";

    /// <summary>When a switch returns cancelled without its own words.</summary>
    internal const string PickerSwitchCancelled = "The switch was cancelled.";

    /// <summary>When a failed read carries no message or code.</summary>
    internal const string PickerFailedUnknown = "Unknown error.";
}
