using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the idle sweep asks about a session's card messages: when one was typed in, and whether one is on its way.</summary>
/// <param name="wakes">The card queue.</param>
/// <param name="turns">What the delivery remembers.</param>
[AwService(AwServiceLifetime.Scoped, typeof(ISessionMessages))]
internal sealed class CardWakeMessages(ICardWakes wakes, CardWakeTurns turns) : ISessionMessages
{
    // why: the times are only in memory, so after a restart a message may have been typed right before it: then the start counts as the time
    public DateTimeOffset? DeliveredAt(LaunchId launch) => turns.DeliveredAt(launch) ?? turns.Since;

    // why: a queue that can't be read may hold a message, so the sweep ends nothing then
    public async ValueTask<bool> Waiting(LaunchId launch, CancellationToken cancellationToken) =>
        await wakes.OpenFor(launch.Value, cancellationToken).ConfigureAwait(false) is not { IsError: false } open || open.Value.Any(static w => !w.Failed);
}
