using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Wait for one batch of events (GET /sindri/mate/events, 'sindri mate watch').</summary>
/// <param name="After">The cursor of the last batch, which acknowledges it; an older one reads history; null starts at the saved progress.</param>
/// <param name="For">How long to wait at most; null waits until an event arrives.</param>
// why: a query though it saves the watch's own progress (the cursor the caller passes back): it changes nothing of the domain and appends nothing
internal sealed record WatchMateRequest(long? After = null, TimeSpan? For = null) : IQuery<MateBatch>;
