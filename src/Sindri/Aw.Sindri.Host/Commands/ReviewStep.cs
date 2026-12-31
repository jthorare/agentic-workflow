using Aw.Sindri.Contracts.Reviews.Http;

namespace Aw.Sindri.Host.Commands;

/// <summary>What the review loop does next.</summary>
/// <param name="Prompt">The text to show, or null when the loop is over.</param>
/// <param name="Send">A review request to send now (then show <paramref name="Prompt"/>), or null.</param>
/// <param name="Tally">What <paramref name="Send"/> counts as, once the server has taken it; null when nothing is sent.</param>
internal sealed record ReviewStep(string? Prompt, ReviewContextMapRequest? Send = null, ReviewTally? Tally = null);
