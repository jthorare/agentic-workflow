namespace Aw.Sindri.Core.Launch;

/// <summary>What a workflow step says on its node while the card's agent is in its way (issue 6086). Each sentence begins with <see cref="Sentence"/>.</summary>
public static class CardWaits
{
    /// <summary>How each sentence begins.</summary>
    public const string Sentence = "Waiting for the card's agent";

    /// <summary>The agent is still starting.</summary>
    public const string Starting = Sentence + " to finish starting.";

    /// <summary>The agent is in a turn, or nothing says that it is at rest.</summary>
    public const string Turn = Sentence + " to finish its turn.";

    /// <summary>The agent asks the owner something.</summary>
    public const string Asking = Sentence + ": it asks you something.";

    /// <summary>Background work of the agent still runs.</summary>
    public const string Background = Sentence + " to finish its background work.";

    /// <summary>A message waits for the agent.</summary>
    public const string Text = Sentence + " to take your message.";

    /// <summary>The owner typed in the agent's terminal a short while ago.</summary>
    public const string Typing = Sentence + ": you typed in its terminal in the last 5 minutes.";

    /// <summary>A person holds the agent's terminal.</summary>
    public const string Held = Sentence + ": you hold its terminal.";

    /// <summary>The agent did not stop.</summary>
    public const string Stopping = Sentence + " to stop.";

    /// <summary>The agent of another run has the card.</summary>
    public const string Other = Sentence + " of another run to finish.";
}
