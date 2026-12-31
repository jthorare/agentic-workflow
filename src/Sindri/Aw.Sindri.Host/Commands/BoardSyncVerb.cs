using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Core;
using BoardId = Aw.Sindri.Contracts.Ids.BoardId;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board sync &lt;board&gt; [--json] [--no-start]' (issue 5524): client of POST /sindri/boards/{board}/sync-linear.
/// 'sindri board assign &lt;board&gt;' (POST /sindri/boards/{board}/assignee) is the opt-in of a manual board to their Linear assignments, followed by the same sync.
/// Pulls issues from the board's linked Linear project and prints added/updated/skipped counts.
/// </summary>
internal sealed class BoardSyncVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null, bool assign = false)
{
    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Board: { } board } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + BoardVerbs.Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var route = "/sindri/boards/" + Uri.EscapeDataString(board) + (assign ? "/assignee" : "/sync-linear");
        var answer = await client.Post<SyncBoardLinearRequest, SyncBoardLinearResponse>(route, new SyncBoardLinearRequest(board), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var synced = answer.Value.Value;
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(
                string.Create(CultureInfo.InvariantCulture, $"synced {synced.BoardId.Value} ({synced.ProjectKey ?? "Assigned to me"}): {synced.Added} added, {synced.Updated} updated, {synced.Skipped} skipped, {synced.Removed} removed ({synced.Total} total)\n"),
                0).ConfigureAwait(false);
    }

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Board: null, Json: false, NoStart: false);
        foreach (var word in args)
        {
            parsed = word switch
            {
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

    private sealed record Parsed(string? Board, bool Json, bool NoStart);
}
