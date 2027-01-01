using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>One agent a person can pick, with its models (issue 5696).</summary>
/// <param name="Id">The wire id, as 'provider' takes it.</param>
/// <param name="Name">The name on screen.</param>
/// <param name="CanStart">Whether it can start on this computer now.</param>
/// <param name="Why">Why it can't start, in the words of a card's list; null when it can.</param>
/// <param name="Models">Its models, cheapest first; a model whose place is not known comes last.</param>
/// <param name="ModelsProblem">Why an installed agent has no models here; null when it has some, or is not installed.</param>
/// <param name="ReadAt">When what it has left was seen; when nothing is known of that, when its models were read.</param>
/// <param name="Room">Whether it has usage left.</param>
/// <param name="ResetsAt">When the usage window with the least left starts over; null when nothing says it.</param>
/// <param name="PercentLeft">The share left in that window, 0 to 100; null when nothing says it.</param>
internal sealed record AgentChoice(
    AgentId Id,
    string Name,
    bool CanStart,
    string? Why,
    IReadOnlyList<AgentChoiceModel> Models,
    string? ModelsProblem,
    DateTimeOffset ReadAt,
    AgentRoom Room,
    DateTimeOffset? ResetsAt,
    double? PercentLeft);
