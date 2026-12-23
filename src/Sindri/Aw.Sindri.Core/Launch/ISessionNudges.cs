
namespace Aw.Sindri.Core.Launch;

/// <summary>Types one line into a launched Step session's prompt (the idle sweep's one re-prompt); the tmux host can, the others can't.</summary>
public interface ISessionNudges
{
    /// <summary>Types <paramref name="text"/> and Enter into the launch's session, after any line being typed into it.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="text">One line of text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when the host took it; false when the session is gone, the host can't type into it or could not be asked.</returns>
    public ValueTask<bool> Send(LaunchId launch, string text, CancellationToken cancellationToken);

    /// <summary>As <see cref="Send"/>, but types nothing when another line, a card reply or a timer's, is being typed into the session.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="text">One line of text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What became of the line.</returns>
    public ValueTask<NudgeSent> TrySend(LaunchId launch, string text, CancellationToken cancellationToken);
}
