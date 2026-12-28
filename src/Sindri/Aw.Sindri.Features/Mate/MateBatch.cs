using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>What one watch answers.</summary>
/// <param name="Events">The events, oldest first.</param>
/// <param name="Cursor">Pass it as 'after' on the next watch to acknowledge this batch; null for history and a timeout.</param>
/// <param name="HistoryAfter">The 'after' of the next page of history, or null.</param>
/// <param name="History">Whether this reads acknowledged history, which moves nothing.</param>
/// <param name="TimedOut">Whether 'for' passed with nothing to deliver.</param>
internal sealed record MateBatch(IReadOnlyList<MateEvent> Events, long? Cursor = null, long? HistoryAfter = null, bool History = false, bool TimedOut = false);
