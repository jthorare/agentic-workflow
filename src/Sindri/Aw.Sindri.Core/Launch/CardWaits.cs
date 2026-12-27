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

    /// <summary>A person holds the agent's terminal, or has it open.</summary>
    public const string Held = Sentence + ": a terminal is open on it.";

    /// <summary>The card is hands-off.</summary>
    public const string HandsOff = Sentence + ": the card is hands-off.";

    /// <summary>Text typed in the agent's terminal is not sent yet.</summary>
    public const string Unsent = Sentence + ": text typed in its terminal is not sent yet.";

    /// <summary>Nothing says whether the agent works or rests.</summary>
    public const string Unknown = Sentence + ": Sindri can't tell yet whether it is working.";

    /// <summary>The agent did not stop.</summary>
    public const string Stopping = Sentence + " to stop.";

    private const string Step = Sentence + " of the step '";
    private const string SomeStep = Sentence + " of another step of this run";

    /// <summary>Whether the sentence is one of <see cref="OtherStep"/>: the agent in the way is the run's own.</summary>
    /// <param name="reason">A sentence a step waits with.</param>
    /// <returns>True for another step of the same run.</returns>
    public static bool IsOtherStep(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return reason.StartsWith(Step, StringComparison.Ordinal) || reason.StartsWith(SomeStep, StringComparison.Ordinal);
    }

    /// <summary>The agent of another step of the same run has the card.</summary>
    /// <param name="step">The other step's node, or null while nothing says which.</param>
    /// <returns>The sentence.</returns>
    public static string OtherStep(string? step) => $"{Sentence} of {(step is null ? "another step of this run" : $"the step '{step}'")} to finish.";

    /// <summary>The agent of another run has the card.</summary>
    /// <param name="workflow">The other run's workflow.</param>
    /// <returns>The sentence.</returns>
    public static string Other(string workflow) => $"{Sentence} of the workflow '{workflow}' to finish.";
}
