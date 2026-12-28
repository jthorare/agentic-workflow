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

    /// <summary>Types one line and Enter.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="line">One line without control characters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What arrived.</returns>
    public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken);
}
