namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The plain sentences for a refused start (SND-WAKE), said for a column's skill (issues 6086 and 6782). The app has the same words for a
/// pressed Start and shares no layer with this project; an architecture test holds the two together.
/// </summary>
internal static class CardRefusalWords
{
    internal const string QueueFull = "Too many messages wait for this card. Try again when the agent has taken one.";
    internal const string UncertainEarlier = "An earlier message to this card may not have arrived. Check the agent's terminal, then release it.";
    internal const string AgentUnavailable = "The agent's app isn't installed or signed in on this computer. Sign in to it, then try again.";
    internal const string OutOfUsage = "The agent is out of usage. Try again when it resets.";
    internal const string TriesUsed = "Three tries on this card failed. Look at its last agent before you try again.";
    internal const string ChooseRepository = "Choose a repository, and the agent starts there.";
    internal const string SkillValueMissing = "The card has no usable value for a skill, such as a ticket or a pull request. Add or correct it, then try again.";
    internal const string NotEntered = "The text stands in the agent's input box and was not sent. Open the agent's terminal and press Enter yourself.";
}
