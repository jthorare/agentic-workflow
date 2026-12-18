using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>
/// The run occurrence of a polled event: delegates to <see cref="GraphOccurrence.Of"/> so all hash-derived live runs share one 9-digit range (<c language="text">100,000,000..999,999,998</c>).
/// </summary>
internal static class DeliveryOccurrence
{
    /// <summary>Turns a delivery id into its occurrence number.</summary>
    /// <param name="deliveryKey">The event's delivery id ('github:1001').</param>
    /// <returns>A number from 100,000,000 to 999,999,998.</returns>
    internal static int Of(string deliveryKey) => GraphOccurrence.Of(deliveryKey);
}
