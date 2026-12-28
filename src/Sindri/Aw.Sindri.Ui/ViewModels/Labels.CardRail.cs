namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a card's side rail where no agent runs (issue 6774).</summary>
internal static partial class Labels
{
    /// <summary>The button that starts the card's first agent.</summary>
    internal const string RailStart = "Start";

    /// <summary>The button that brings an ended agent's conversation back.</summary>
    internal const string RailResume = "Resume";

    /// <summary>Heading of an empty terminal whose card never had an agent.</summary>
    internal const string RailNoAgentTitle = "No agent on this card yet";

    /// <summary>Heading of an empty terminal whose card's agent ended.</summary>
    internal const string RailEndedTitle = "The agent on this card ended";

    internal const string RailStoppedTitle = "You stopped the agent on this card";

    /// <summary>What Start does.</summary>
    internal const string RailStartBody = "Start opens its terminal here.";

    /// <summary>The heading of the empty terminal when the card's seat was not read.</summary>
    internal const string RailUnknownTitle = "Sindri can't tell if an agent runs on this card";

    /// <summary>What Start does then.</summary>
    internal const string RailUnknownBody = "Start opens its terminal, or the running agent's.";

    /// <summary>What Resume does.</summary>
    internal const string RailResumeBody = "Resume goes on in the same conversation.";

    /// <summary>Heading while the card's seat is read.</summary>
    internal const string RailLooking = "Looking for the card's agent…";

    /// <summary>Heading for an agent this panel has no terminal for.</summary>
    internal const string RailAgentElsewhere = "The card's agent can't be shown here";

    /// <summary>Under the list of agents, for one that gets messages only in its terminal.</summary>
    internal const string RailAgentInTerminal = "This agent can't report the end of its turn, so it gets messages only in its terminal.";

    /// <summary>Under the list of agents, when the shown one can't start; the list says why.</summary>
    internal const string RailAgentCannotStart = "Start can't start this agent here. Pick another one.";

    /// <summary>Above the list of repositories, for a card that has none.</summary>
    internal const string RailRepoTitle = "Choose the card's repository, then press Start";

    /// <summary>The body and the bar of an ended agent whose conversation is gone.</summary>
    internal const string RailLostBody = "The old conversation is lost. Start begins a new one.";

    /// <summary>A started session that did not appear.</summary>
    internal const string RailNoTerminal = "The agent's terminal hasn't appeared.";

    /// <summary>Dials the started session again.</summary>
    internal const string RailTryAgain = "Try again";
}
