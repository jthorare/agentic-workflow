using Aw.Sindri.Core.Ids;
namespace Aw.Sindri.Core.Launch;

/// <summary>What the idle sweep asks about the messages of a launch's session, so it never ends an agent that was just given one or is about to get one.</summary>
public interface ISessionMessages
{
    /// <summary>When a message was last typed into the launch's session, as far as this process knows: after a restart that is its start.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time; null when no message can have been.</returns>
    public DateTimeOffset? DeliveredAt(LaunchId launch);

    /// <summary>Whether a kept message waits for the launch's session or is being sent to it.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when one does, and when that can't be read.</returns>
    public ValueTask<bool> Waiting(LaunchId launch, CancellationToken cancellationToken);
}
