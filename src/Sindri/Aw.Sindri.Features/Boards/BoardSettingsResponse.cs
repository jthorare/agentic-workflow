using System.Globalization;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>Response wrapping updated board settings (issue 5248).</summary>
internal sealed record BoardSettingsResponse(BoardRow Board, long Sequence)
{
    /// <summary>The settings in one line, for the command line and the MCP tool.</summary>
    internal string Line()
    {
        var limit = Board.MaxConcurrentAgents is { } most ? " maxConcurrentAgents=" + most.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return $"board {Board.Id.Value} autoMove={(Board.AutoMove ? "on" : "off")}{limit}";
    }
}
