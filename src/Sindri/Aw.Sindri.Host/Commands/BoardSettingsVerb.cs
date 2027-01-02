using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board settings &lt;board&gt; [--auto-move on|off] [--max-agents N]': client of POST /sindri/boards/{board}/settings. A setting left out stays as it is;
/// '--max-agents 0' takes the board's limit away.
/// </summary>
internal sealed class BoardSettingsVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "board settings <board> [--auto-move <enabled>] [--max-agents <n>]"
        + " [--auto-merge-proven <enabled>] [--require-sweeps <enabled> --require-live-app-pack <enabled>]"
        + ProofRunnerFlags.Usage
        + " [--json] [--no-start] [--proof-runner-cmd <program> <arguments>...]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Parse(args) is not { Board: { } board } command)
        {
            return await output.Error(SindriErrors.InvalidInput.With(
                "usage: sindri " + Usage
                + " (name a setting; --auto-move on or off; --max-agents 0 is no limit; "
                + "--proof-runner-cmd takes every word after it, so it comes last; the two --require flags go together)")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var kept = command.Proof.ChangesOnly ? await Kept(board, ct).ConfigureAwait(false) : (ProofRunnerConfig?)null;
        return kept.IsError ? await output.Error(kept.Error).ConfigureAwait(false) : await Save(board, command, kept.Value, ct).ConfigureAwait(false);
    }

    // why read first: the board keeps the command as one value, so a change of one flag sends the others back as they are
    private async Task<Result<ProofRunnerConfig?>> Kept(string board, CancellationToken ct)
    {
        var now = await client.GetView<GetBoardsResponse>("/sindri/boards/" + Uri.EscapeDataString(board), ct).ConfigureAwait(false);
        return now.IsError ? now.Error
            : now.Value.Value.Board?.Board.ProofRunner is { } kept ? kept
            : SindriErrors.InvalidInput.With("the board has no proof command yet (fix: add --proof-runner-cmd <program> <arguments> at the end)");
    }

    private async Task<int> Save(string board, Parsed command, ProofRunnerConfig? kept, CancellationToken ct)
    {
        var route = "/sindri/boards/" + Uri.EscapeDataString(board) + "/settings";
        var body = new SetBoardSettingsBody(command.AutoMove, command.MaxAgents, command.AutoMergeProven, command.Policy(),
            command.Proof.Apply(kept));
        var answer = await client.Post<SetBoardSettingsBody, BoardSettingsResponse>(route, body, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return command.Json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Line(answer.Value.Value.Board) + "\n", 0).ConfigureAwait(false);
    }

    // the settings that take a value; null for one that is given twice or has a value it can't take
    private static readonly Dictionary<string, Func<Parsed, string, Parsed?>> _valued = new(StringComparer.Ordinal)
    {
        ["--auto-move"] = static (parsed, word) => parsed.AutoMove is null && OnOff(word) is { } on ? parsed with { AutoMove = on } : null,
        ["--max-agents"] = static (parsed, word) => parsed.MaxAgents is null && Number(word) is { } limit ? parsed with { MaxAgents = limit } : null,
        ["--auto-merge-proven"] = static (parsed, word) =>
            parsed.AutoMergeProven is null && OnOff(word) is { } on ? parsed with { AutoMergeProven = on } : null,
        ["--require-sweeps"] = static (parsed, word) => parsed.Sweeps is null && OnOff(word) is { } on ? parsed with { Sweeps = on } : null,
        ["--require-live-app-pack"] = static (parsed, word) => parsed.LivePack is null && OnOff(word) is { } on ? parsed with { LivePack = on } : null,
    };

    private static Parsed? Parse(string[] args)
    {
        var parsed = new Parsed(Board: null, AutoMove: null, MaxAgents: null, Json: false, NoStart: false);
        var words = new Queue<string>(args);
        while (words.TryDequeue(out var word))
        {
            var next = ProofRunnerFlags.Takes(word)
                ? words.TryDequeue(out var given) && parsed.Proof.With(word, given) is { } proof ? parsed with { Proof = proof } : null
                : _valued.TryGetValue(word, out var set) ? words.TryDequeue(out var value) ? set(parsed, value) : null : Bare(parsed, word, words);
            if (next is null)
            {
                return null;
            }

            parsed = next;
        }

        return parsed.Says ? parsed : null;
    }

    private static Parsed? Bare(Parsed parsed, string word, Queue<string> words) => word switch
    {
        "--proof-runner-cmd" when words.Count > 0 => Rest(parsed, words),
        "--json" when !parsed.Json => parsed with { Json = true },
        "--no-start" when !parsed.NoStart => parsed with { NoStart = true },
        _ when parsed.Board is null && !word.StartsWith("--", StringComparison.Ordinal) => parsed with { Board = word },
        _ => null,
    };

    internal static int? Number(string word) => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    // why every word that is left: the command's own flags are its own, so '--json' after it goes to the command
    private static Parsed Rest(Parsed parsed, Queue<string> words)
    {
        string[] command = [.. words];
        words.Clear();
        return parsed with { Proof = parsed.Proof with { Command = command } };
    }

    internal static bool? OnOff(string word) => word switch
    {
        "on" or "true" => true,
        "off" or "false" => false,
        _ => null,
    };

    private static string Line(BoardRow board)
    {
        var limit = board.MaxConcurrentAgents is { } most ? " maxConcurrentAgents="
            + most.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return $"board {board.Id.Value} autoMove={(board.AutoMove ? "on" : "off")}{limit}";
    }

    private sealed record Parsed(string? Board, bool? AutoMove, int? MaxAgents, bool Json, bool NoStart)
    {
        internal bool? AutoMergeProven { get; init; }

        internal bool? Sweeps { get; init; }

        internal bool? LivePack { get; init; }

        internal ProofRunnerFlags Proof { get; init; } = new();

        // why both or neither: the board keeps the two rules as one value, so half of it would switch the other rule off without a word
        internal bool Says => Sweeps.HasValue == LivePack.HasValue
            && (Proof.Says || AutoMove is not null || MaxAgents is not null || AutoMergeProven is not null || Sweeps is not null);

        internal BoardClosePolicy? Policy() => Sweeps is { } sweeps && LivePack is { } pack ? new BoardClosePolicy(sweeps, pack) : null;
    }
}
