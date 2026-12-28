namespace Aw.Sindri.Features.GetEndedSessionMessage;

/// <summary>The words of <see cref="GetEndedSessionMessageResponse.State"/>.</summary>
internal static class EndedMessageStates
{
    /// <summary>The message is there.</summary>
    internal const string Said = "said";

    /// <summary>The conversation is no longer on this computer, or the agent wrote no message in it.</summary>
    internal const string Missing = "missing";

    /// <summary>The agent never reported its session id, so nobody knows which conversation it had.</summary>
    internal const string Unrecorded = "unrecorded";
}
