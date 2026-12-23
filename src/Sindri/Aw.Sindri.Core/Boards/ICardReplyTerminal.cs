using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Boards;

/// <summary>Types a card reply into a launch's live terminal (port).</summary>
public interface ICardReplyTerminal
{
    /// <summary>Whether the launch's terminal exists and takes input.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when a line can be typed now.</returns>
    public ValueTask<bool> Ready(LaunchId launch, CancellationToken cancellationToken);

    /// <summary>Types one line and Enter.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="line">One line without control characters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What arrived.</returns>
    public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken);
}
