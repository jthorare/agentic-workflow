using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board wall &lt;board&gt; [--rebuild] [--json] [--no-start]' (boards spec PR 12): a client of POST /sindri/boards/{board}/wall.
/// Builds or rebuilds a dedicated horizontal Rex Wall session from the board's live tmux panes (`rex split --split=right --ratio round(100*remaining/(remaining+1))`),
/// and surfaces partial-sync `SND-BOARD-006` when external non-tmux Rex blocks cannot be tiled. Exit 0 synced, 1 not running or Rex unavailable, 2 invalid or refused.
/// </summary>
internal sealed class BoardWallCommand(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board wall <board> [--rebuild] [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Board: { } board } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        if (!RexBlockId.IsValid(board))
        {
            return await output.Error(SindriErrors.InvalidInput.With($"'{board}' is not a valid board id")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = $"/sindri/boards/{Uri.EscapeDataString(board)}/wall";
        var answer = await client.Post<SyncRexWallRequest, SyncRexWallResponse>(route, new SyncRexWallRequest(board, command.Rebuild), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Format(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private static string Format(SyncRexWallResponse res)
    {
        var sb = new StringBuilder();
        var ratios = res.SplitRatios.Count > 0 ? $" (ratios: {string.Join(", ", res.SplitRatios)})" : string.Empty;
        _ = sb.AppendLine(CultureInfo.InvariantCulture, $"synced {res.SessionName}: {res.TiledTargets.Count} tiled pane(s){ratios}");
        foreach (var target in res.TiledTargets)
        {
            _ = sb.AppendLine(CultureInfo.InvariantCulture, $"  tiled: {target}");
        }

        if (res.ExternalRexBlocks.Count > 0)
        {
            _ = sb.AppendLine(CultureInfo.InvariantCulture, $"warning {res.WarningCode ?? SindriErrors.RexWallPartialSync.Code}: {res.WarningDetail ?? "external Rex blocks kept separate"}");
            foreach (var block in res.ExternalRexBlocks)
            {
                _ = sb.AppendLine(CultureInfo.InvariantCulture, $"  external rex: {block}");
            }
        }

        return sb.ToString();
    }

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Board: null, Rebuild: false, Json: false, NoStart: false);
        foreach (var word in args)
        {
            parsed = word switch
            {
                "--rebuild" when !parsed.Rebuild => parsed with { Rebuild = true },
                "--json" when !parsed.Json => parsed with { Json = true },
                "--no-start" when !parsed.NoStart => parsed with { NoStart = true },
                _ when parsed.Board is null && !word.StartsWith("--", StringComparison.Ordinal) => parsed with { Board = word },
                _ => null,
            };
            if (parsed is null)
            {
                return null;
            }
        }

        return parsed.Board is null ? null : parsed;
    }

    private sealed record Parsed(string? Board, bool Rebuild, bool Json, bool NoStart);
}
