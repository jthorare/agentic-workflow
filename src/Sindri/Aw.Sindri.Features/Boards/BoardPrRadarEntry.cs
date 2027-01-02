using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Boards;

/// <summary>One PR the radar flags. Its title and author come from the forge, so a reader fences them.</summary>
/// <param name="Board">The board the PR was found on.</param>
/// <param name="Pr">The PR reference, owner/name#number.</param>
/// <param name="Title">The PR's title (forge text).</param>
/// <param name="Author">The PR's author (forge text).</param>
/// <param name="Url">The PR's link, or null.</param>
/// <param name="Radar">Why it counts as left behind.</param>
/// <param name="Ci">The CI roll-up on the head, or null when unknown.</param>
/// <param name="Conflict">True when the PR does not merge cleanly, null when unknown.</param>
/// <param name="UpdatedAt">When the PR last changed.</param>
public sealed record BoardPrRadarEntry(string Board, string Pr, string Title, string Author, string? Url, BoardRadar Radar, ReviewCi? Ci, bool? Conflict, DateTimeOffset UpdatedAt);
