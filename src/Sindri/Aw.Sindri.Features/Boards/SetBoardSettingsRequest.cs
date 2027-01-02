using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Updates board-level automation settings (`auto_move`, issue 5248, and how many agents run at a time); a field left out stays as it is, and a limit of 0 takes it away.</summary>
internal sealed record SetBoardSettingsRequest(string Board, bool? AutoMove = null, int? MaxConcurrentAgents = null,
    bool? AutoMergeProven = null, BoardClosePolicy? ClosePolicy = null, ProofRunnerConfig? ProofRunner = null) : ICommand<BoardSettingsResponse>
{
    /// <summary>A column to add when the board has none of that name; only 'enable-proof-gate' sends it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? NewColumn { get; init; }
}
