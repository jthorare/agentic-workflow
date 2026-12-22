using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Boards;

/// <summary>What became of one typed line.</summary>
public enum CardReplySend
{
    /// <summary>Nothing was typed.</summary>
    Refused = 1,

    /// <summary>The line and Enter arrived.</summary>
    Sent,

    /// <summary>Some of it may have arrived.</summary>
    Unknown,
}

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
