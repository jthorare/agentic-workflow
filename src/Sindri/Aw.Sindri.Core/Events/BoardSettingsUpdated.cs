using System.Text.Json.Serialization;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.settings.updated' (issue 5248): updates board-level automation settings such as AutoMove.</summary>
/// <param name="Board">The board id.</param>
/// <param name="AutoMove">Whether bound workflows may automatically move cards to their outcome destination.</param>
/// <param name="AutoMergeProven">Whether proven heads may merge.</param>
/// <param name="ClosePolicy">The owner's closing requirements.</param>
/// <param name="ProofRunner">The owner's command.</param>
public sealed record BoardSettingsUpdated(BoardId Board, bool? AutoMove = null, bool? AutoMergeProven = null,
    BoardClosePolicy? ClosePolicy = null, ProofRunnerConfig? ProofRunner = null)
{
    /// <summary>How many agents of the board's cards may run at a time: 0 takes the limit away, null leaves it as it is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxConcurrentAgents { get; init; }

    /// <summary>The board's columns from now on, left to right; null leaves them as they are.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Columns { get; init; }

    /// <summary>The board's limit after this event.</summary>
    /// <param name="before">The limit before it.</param>
    /// <returns>The limit, or null for none.</returns>
    public int? LimitAfter(int? before) => MaxConcurrentAgents is { } set ? (set > 0 ? set : null) : before;
}
