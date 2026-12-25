using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the idle sweep asks about a session's card messages: when one was typed in, and whether one is on its way.</summary>
/// <param name="wakes">The card queue.</param>
/// <param name="turns">What the delivery remembers.</param>
internal sealed class CardWakeMessages(ICardWakes wakes, CardWakeTurns turns) : ISessionMessages
{
    public DateTimeOffset? DeliveredAt(LaunchId launch) => turns.DeliveredAt(launch);

    public async ValueTask<bool> Waiting(LaunchId launch, CancellationToken cancellationToken) =>
        await wakes.OpenFor(launch.Value, cancellationToken).ConfigureAwait(false) is null;
}
