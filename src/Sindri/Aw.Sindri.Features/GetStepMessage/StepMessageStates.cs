namespace Aw.Sindri.Features.GetStepMessage;

/// <summary>The words of <see cref="GetStepMessageResponse.State"/>.</summary>
internal static class StepMessageStates
{
    /// <summary>The message is there.</summary>
    internal const string Said = "said";

    /// <summary>The conversation is no longer on this computer, or the agent wrote no message in it.</summary>
    internal const string Missing = "missing";

    /// <summary>Sindri has no record of which conversation the step had.</summary>
    internal const string Unrecorded = "unrecorded";

    /// <summary>An agent step has not ended.</summary>
    internal const string Running = "running";

    /// <summary>There is no such agent step that ended.</summary>
    internal const string None = "none";
}
