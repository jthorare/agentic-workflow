namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One agent's terminal, as <see cref="AgentPrompt"/> needs it: tmux and Rex each give their own calls.</summary>
/// <param name="Screen">The screen with its styles, or null when it can't be read.</param>
/// <param name="Type">Types a text; false when it was not typed.</param>
/// <param name="Press">Presses a named key; false when it was not pressed.</param>
/// <param name="Pause">Waits until the agent has drawn what a key did.</param>
/// <param name="Idle">Whether the agent's turn is known to be over. The screen doesn't tell, and Escape stops a turn that runs.</param>
internal sealed record PromptTerminal(Func<ValueTask<string?>> Screen, Func<string, ValueTask<bool>> Type, Func<string, ValueTask<bool>> Press, Func<ValueTask> Pause, Func<bool> Idle)
{
    /// <summary>Set for the careful way of typing.</summary>
    internal CarefulTyping? Careful { get; init; }
}
