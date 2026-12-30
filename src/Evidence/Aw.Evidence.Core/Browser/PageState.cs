namespace Aw.Evidence.Core.Browser;

/// <summary>What the browser knows about the page it shows.</summary>
/// <param name="Status">The HTTP status the page's document came with, or null before any page.</param>
/// <param name="Problem">Why the page can't be judged: it came with an error status, or it is blank after an error of its own; null when it can.</param>
public sealed record PageState(int? Status, string? Problem);
