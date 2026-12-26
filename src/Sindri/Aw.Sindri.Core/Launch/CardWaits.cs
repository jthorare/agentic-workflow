namespace Aw.Sindri.Core.Launch;

/// <summary>The words of a step that waits for its card's own agent: the claim writes them, the workflow knows them again to show them on the node.</summary>
public static class CardWaits
{
    /// <summary>What every wait's sentence begins with.</summary>
    public const string Sentence = "Waiting for the card's agent";

    /// <summary>The agent is being started.</summary>
    public const string Starting = Sentence + " to finish starting.";

    /// <summary>The agent is in the middle of a turn.</summary>
    public const string Turn = Sentence + " to finish its turn.";

    /// <summary>A person holds the agent's terminal.</summary>
    public const string Held = Sentence + ": you hold its terminal.";

    /// <summary>The agent did not stop yet.</summary>
    public const string Stopping = Sentence + " to stop.";
}
