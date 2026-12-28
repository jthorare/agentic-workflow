using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Agents that ended together.</summary>
/// <param name="Ended">How many ended; 0 when there is nothing to bring back.</param>
/// <param name="At">When the first of them ended; it names the group in the POST. Left out when there is none.</param>
/// <param name="TerminalsClosed">True when their terminals were closed; false when Sindri only lost them, as after a restart of the computer.</param>
/// <param name="Cards">The cards whose agents were at work: the ones that come back.</param>
public sealed record GetEndedAgentsResponse(
    int Ended,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? At,
    bool TerminalsClosed,
    IReadOnlyList<BoardCardId> Cards);
