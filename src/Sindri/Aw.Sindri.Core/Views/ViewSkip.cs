namespace Aw.Sindri.Core.Views;

/// <summary>An event a projection passed over on purpose: it folded nothing and the page went on, where a failure would have stalled it (<see cref="ViewStall"/>). The projector logs it.</summary>
/// <param name="Sequence">Its ledger sequence.</param>
/// <param name="Type">Its event type.</param>
/// <param name="Detail">Why it was passed over, naming the row that is missing.</param>
public sealed record ViewSkip(long Sequence, string Type, string Detail);
