using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>One request to recheck a key. A redelivered event carries the same <paramref name="DeliveryId"/>.</summary>
/// <param name="Key">What to read.</param>
/// <param name="DeliveryId">The delivery's id: the forge delivery, the manual press or the poll tick.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="CardVersion">The board card's version for a plan event; null for the other sources.</param>
public sealed record RecheckDelivery(RecheckKey Key, RecheckDeliveryId DeliveryId, RecheckSource Source, long? CardVersion);
