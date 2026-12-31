using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Core;
using ArchiveBoardBody = Aw.Sindri.Contracts.Boards.ArchiveBoardBody;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board archive|delete &lt;board&gt; [--restore] [--json] [--no-start]': client of POST /sindri/boards/{board}/archive.
/// Hides a board from active views and stops stage workflows and Linear sync; pass --restore to bring it back.
/// </summary>
internal sealed class BoardArchiveVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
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

        var route = "/sindri/boards/" + Uri.EscapeDataString(board) + "/archive";
        var answer = await client.Post<ArchiveBoardBody, ArchiveBoardResponse>(route, new ArchiveBoardBody(Archived: !command.Restore),
            ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var updated = answer.Value.Value;
        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(
                $"{(updated.Board.Archived ? "archived" : "restored")} {updated.Board.Id.Value} ({updated.Board.Name})\n",
                0).ConfigureAwait(false);
    }

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Board: null, Restore: false, Json: false, NoStart: false);
        foreach (var word in args)
        {
            parsed = word switch
            {
                "--restore" when !parsed.Restore => parsed with { Restore = true },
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

    private sealed record Parsed(string? Board, bool Restore, bool Json, bool NoStart);
}
