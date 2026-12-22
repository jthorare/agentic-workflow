namespace Aw.Sindri.Features.Mate;

/// <summary>Wait for one batch of events (GET /sindri/mate/events, 'sindri mate watch').</summary>
/// <param name="After">The cursor of the last batch, which acknowledges it; an older one reads history; null starts at the saved progress.</param>
/// <param name="For">How long to wait at most; null waits until an event arrives.</param>
internal sealed record WatchMateRequest(long? After = null, TimeSpan? For = null);
