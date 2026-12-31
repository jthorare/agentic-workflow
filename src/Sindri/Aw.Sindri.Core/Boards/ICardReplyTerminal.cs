using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Boards;

/// <summary>Types a card reply into a launch's live terminal (port).</summary>
public interface ICardReplyTerminal
{
    /// <summary>Whether the launch's terminal takes a line now, and why not.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns><see cref="TerminalInput.Ready"/> when a line can be typed now, else the cause.</returns>
    public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken);

    /// <summary>Whether the agent's input box can be seen and is empty.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>False also for an agent whose box can't be read.</returns>
    public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken);

    /// <summary>Whether the agent has drawn its input box or a question. A resumed Claude Code reports its start before it draws, and text typed then can get lost (issue 7124).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>False also when the screen can't be read.</returns>
    public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken);

    /// <summary>Whether a typed line still stands in the agent's input box.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="line">The line as it was given to <see cref="Send"/>.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>False also when no box can be read.</returns>
    public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken);

    /// <summary>Types a column skill only into an empty Codex prompt and verifies the text before Enter.</summary>
    /// <param name="launch">The card's live Codex launch.</param>
    /// <param name="line">The validated column skill line.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Refused when the terminal cannot check the prompt.</returns>
    public ValueTask<CardReplySend> SendCodexSkill(LaunchId launch, string line, CancellationToken cancellationToken) =>
        ValueTask.FromResult(CardReplySend.Refused);

    /// <summary>Types one line and Enter.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="line">One line without control characters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What arrived.</returns>
    public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken);
}
