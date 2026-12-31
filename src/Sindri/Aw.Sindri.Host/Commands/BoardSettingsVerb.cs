using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board settings &lt;board&gt; [--auto-move on|off] [--max-agents N]': client of POST /sindri/boards/{board}/settings. A setting left out stays as it is;
/// '--max-agents 0' takes the board's limit away.
/// </summary>
internal sealed class BoardSettingsVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board settings <board> [--auto-move <enabled>] [--max-agents <n>] [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Board: { } board } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage + " (name a setting; --auto-move on or off; --max-agents 0 is no limit)")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = "/sindri/boards/" + Uri.EscapeDataString(board) + "/settings";
        var answer = await client.Post<BoardEndpoints.SetBoardSettingsBody, BoardSettingsResponse>(route, new BoardEndpoints.SetBoardSettingsBody(command.AutoMove, command.MaxAgents), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Said(answer.Value.Value.Board) + "\n", 0).ConfigureAwait(false);
    }

    /// <summary>The settings in one line.</summary>
    internal static string Said(BoardRow board)
    {
        var limit = board.MaxConcurrentAgents is { } most ? " maxConcurrentAgents=" + most.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return $"board {board.Id.Value} autoMove={(board.AutoMove ? "on" : "off")}{limit}";
    }

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Board: null, AutoMove: null, MaxAgents: null, Json: false, NoStart: false);
        var words = new Queue<string>(args);
        while (words.TryDequeue(out var word))
        {
            var next = word switch
            {
                "--auto-move" when parsed.AutoMove is null && words.TryDequeue(out var move) => OnOff(move) is { } on ? parsed with { AutoMove = on } : null,
                "--max-agents" when parsed.MaxAgents is null && words.TryDequeue(out var max) => int.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) ? parsed with { MaxAgents = limit } : null,
                "--json" when !parsed.Json => parsed with { Json = true },
                "--no-start" when !parsed.NoStart => parsed with { NoStart = true },
                _ when parsed.Board is null && !word.StartsWith("--", StringComparison.Ordinal) => parsed with { Board = word },
                _ => null,
            };
            if (next is null)
            {
                return null;
            }

            parsed = next;
        }

        return parsed is { AutoMove: null, MaxAgents: null } ? null : parsed;
    }

    private static bool? OnOff(string word) => word switch
    {
        "on" or "true" => true,
        "off" or "false" => false,
        _ => null,
    };

    private sealed record Parsed(string? Board, bool? AutoMove, int? MaxAgents, bool Json, bool NoStart);
}
