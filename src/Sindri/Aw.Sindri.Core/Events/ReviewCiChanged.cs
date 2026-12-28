namespace Aw.Sindri.Core.Events;

/// <summary>
/// The 'review.ci.changed' payload (#5996): one pass over the PRs the Reviews list asked about stored something new. It says how many and names none, so the app reads the list again.
/// A pass that found nothing new writes no event.
/// </summary>
/// <param name="Pulls">How many PRs have a new or changed summary.</param>
/// <param name="At">When the pass ended.</param>
public sealed record ReviewCiChanged(int Pulls, DateTimeOffset At);
