using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;
using BoardCardRow = Aw.Sindri.Contracts.Boards.Http.BoardCardRow;
using BoardPrStatus = Aw.Sindri.Contracts.Boards.Http.BoardPrStatus;
using BoardRow = Aw.Sindri.Contracts.Boards.Http.BoardRow;
using ComposedBoard = Aw.Sindri.Contracts.Boards.Http.ComposedBoard;
using SessionLinkRow = Aw.Sindri.Contracts.Boards.Http.SessionLinkRow;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board list|show &lt;board&gt;' (boards spec D14): clients of GET /sindri/boards; 'board create' goes to <see cref="BoardCreateVerb"/>. They start the control plane unless --no-start; inside an agent session they never do (API spec §7). 'show' prints each column's cards,
/// then the open PRs no card holds (PR-only cards) and the 'PRs left behind' count. Exit 1 when the views stall or rebuild (the rows may be partial), as the other view reads do.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console. When it is not, the text is fenced unless --no-fence.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class BoardVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null)
{
    internal const string Usage = "board list [--json] [--fence | --no-fence] [--no-start] | "
        + "session links [--json] [--fence | --no-fence] [--no-start] | "
        + "board show <board> [--finished <n>] [--json] [--fence | --no-fence] [--no-start]"
        + " | board create <name> [--repo <repo>] [--project <key>] [--assigned-to-me] [--columns <names>] [--json] [--no-start]"
        + " | board archive <board> [--restore] [--json] [--no-start]"
        + " | " + BoardSettingsVerb.Usage
        + " | " + BoardProofGateVerb.Usage
        + " | board assign <board> [--json] [--no-start]"
        + " | board sync <board> [--json] [--no-start]"
        + " | " + BoardNumbersVerb.Usage
        + " | " + BoardOutcomesVerb.Usage
        + " | " + BoardBindingVerbs.Usage
        + " | board wall <board> [--rebuild] [--json] [--no-start] | board wall <board> --restore [--json] [--no-start] | "
        + BoardCardVerbs.Usage + " | " + CardProofVerbs.Usage + " | " + CardProofRunVerbs.Usage + " | " + CardProofPolicyVerbs.Usage + " | "
            + CardWakeVerbs.Usage;

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (await Subcommand(args, ct).ConfigureAwait(false) is { } sub)
        {
            return sub;
        }

        var parsed = Parse(args);
        if (parsed.IsError)
        {
            return await output.Error(parsed.Error).ConfigureAwait(false);
        }

        var command = parsed.Value;
        var down = ensureRunning is null ? null : await ensureRunning(!command.NoStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var answer = await client.GetView<GetBoardsResponse>(Route(command), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var read = answer.Value.Value;
        var code = read.AsOf.Stalled || read.AsOf.Rebuilding ? 1 : 0;
        return command.Json
            ? await output.Raw(answer.Value.Body, code).ConfigureAwait(false)
            : await output.Text(Text(command, read) + "\n", code).ConfigureAwait(false);
    }

    private async Task<int?> Subcommand(string[] args, CancellationToken ct) => args switch
    {
        ["create", .. var rest] => await new BoardCreateVerb(client, output, ensureRunning).Run(rest, ct).ConfigureAwait(false),
        ["archive" or "delete", .. var archiveRest] => await new BoardArchiveVerb(client, output, ensureRunning).Run(archiveRest, ct).ConfigureAwait(false),
        ["settings", .. var settingsRest] => await new BoardSettingsVerb(client, output, ensureRunning).Run(settingsRest, ct).ConfigureAwait(false),
        ["enable-proof-gate", .. var gateRest] => await new BoardProofGateVerb(client, output, ensureRunning).Run(gateRest, ct).ConfigureAwait(false),
        ["assign", .. var assignRest] => await new BoardSyncVerb(client, output, ensureRunning, assign: true).Run(assignRest, ct).ConfigureAwait(false),
        ["sync", .. var syncRest] => await new BoardSyncVerb(client, output, ensureRunning).Run(syncRest, ct).ConfigureAwait(false),
        ["wall", .. var wallRest] => await new BoardWallCommand(client, output, ensureRunning).Run(wallRest, ct).ConfigureAwait(false),
        ["numbers", .. var numberRest] => await new BoardNumbersVerb(client, output, ensureRunning, stdoutIsTerminal).Run(numberRest, ct).ConfigureAwait(false),
        ["outcomes", .. var outcomeRest] =>
            await new BoardOutcomesVerb(client, output, ensureRunning, stdoutIsTerminal).Run(outcomeRest, ct).ConfigureAwait(false),
        ["binding", .. var bindingRest] => await new BoardBindingVerbs(client, output, ensureRunning).Run(bindingRest, ct).ConfigureAwait(false),
        ["card", "wake" or "agent", ..] => await new CardWakeVerbs(client, output, ensureRunning, stdoutIsTerminal: stdoutIsTerminal).Run(args, ct).ConfigureAwait(false),
        ["card", "proof-check" or "prove" or "proof", ..] => await new CardProofVerbs(client, output, ensureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["card", "proof-run" or "proof-ingest" or "merge", ..] =>
            await new CardProofRunVerbs(client, output, ensureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["card", "proof-policy" or "proof-accept-baseline", ..] =>
            await new CardProofPolicyVerbs(client, output, ensureRunning).Run(args[1..], ct).ConfigureAwait(false),
        ["card", .. var card] => await new BoardCardVerbs(client, output, ensureRunning, stdoutIsTerminal).Run(card, ct).ConfigureAwait(false),
        _ => null,
    };

    private string Route(Parsed command)
    {
        var fenced = command.Fence ?? !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        string[] asked = [
            .. fenced ? ["fence=1"] : Array.Empty<string>(),
            .. command.Finished is { } finished ? [string.Create(CultureInfo.InvariantCulture, $"finished={finished}")] : Array.Empty<string>()];
        return SindriRoutes.BoardRoot
            + (command.Board is null ? string.Empty : "/" + Uri.EscapeDataString(command.Board))
            + (asked.Length > 0 ? "?" + string.Join('&', asked) : string.Empty);
    }

    private static string Text(Parsed command, GetBoardsResponse read) =>
        string.Equals(command.Verb, "links", StringComparison.Ordinal) ? Links(read.Sessions) : read.Board is { } composed ? Show(composed) : List(read.Boards);

    // '--finished <n>' of 'board show' and the words without it, or null when it is given wrongly
    private static (string[] Words, int? Count)? Finished(string verb, string[] args)
    {
        var at = Array.IndexOf(args, "--finished");
        return at < 1 ? (args, null)
            : verb == "show" && at + 1 < args.Length && int.TryParse(args[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                ? ([.. args[..at], .. args[(at + 2)..]], count)
            : null;
    }

    private static Result<Parsed> Parse(string[] args)
    {
        var verb = args.Length > 0 ? args[0] : string.Empty;
        if (Finished(verb, args) is not { } taken)
        {
            return SindriErrors.InvalidInput.With("usage: sindri " + Usage);
        }

        (args, var finished) = taken;
        var words = args.Skip(1).Where(static a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        var flags = args.Skip(1).Where(static a => a.StartsWith("--", StringComparison.Ordinal)).ToList();
        return flags.TrueForAll(static f => _flags.Contains(f)) && words.Count == WordsOf(verb)
            ? new Parsed(verb, verb == "show" ? words[0] : null, flags.Contains("--json"), flags.Contains("--no-start"),
                flags.Contains("--fence") ? true : flags.Contains("--no-fence") ? false : null, finished)
            : SindriErrors.InvalidInput.With("usage: sindri " + Usage);
    }

    private static int? WordsOf(string verb) => verb switch { "show" => 1, "list" or "links" => 0, _ => null };

    private static readonly HashSet<string> _flags = new(["--json", "--no-start", "--fence", "--no-fence"], StringComparer.Ordinal);

    private sealed record Parsed(string Verb, string? Board, bool Json, bool NoStart, bool? Fence, int? Finished);

    private static string Links(IReadOnlyList<SessionLinkRow> sessions) => sessions.Count == 0
        ? "no session links yet"
        : string.Join('\n', sessions.Select(static s => $"{s.Session.Value}  {s.IssueKey ?? "-"}  {s.PrimaryPr ?? "-"}  card {s.Card?.Value ?? "-"}"));

    private static string List(IReadOnlyList<BoardRow> boards)
    {
        if (boards.Count == 0)
        {
            return "no boards yet";
        }

        var text = new StringBuilder();
        foreach (var board in boards)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{board.Id.Value}  {board.Name}  [{string.Join(" | ", board.Columns)}]").AppendLine(board.Repo is null ? string.Empty : "  " + board.Repo);
        }

        return text.ToString().TrimEnd();
    }

    private static string Show(ComposedBoard composed)
    {
        var text = new StringBuilder();
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"{composed.Board.Name} ({composed.Board.Id.Value})");
        foreach (var column in composed.Board.Columns)
        {
            _ = text.AppendLine(column);
            foreach (var view in composed.Cards.Where(c => string.Equals(c.Card.Column, column, StringComparison.Ordinal)))
            {
                _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {view.Card.Title}{(view.Card.IssueKey is null ? string.Empty : " " + view.Card.IssueKey)}{(view.Pr is null ? string.Empty : "  " + Pr(view.Pr))}{(view.Card.HandsOff ? "  hands-off" : string.Empty)}");
            }

            foreach (var only in composed.PrOnly.Where(o => string.Equals(o.Column, column, StringComparison.Ordinal)))
            {
                _ = text.AppendLine(CultureInfo.InvariantCulture, $"  PR-only: {only.Pr.Title}  {Pr(only.Pr)}");
            }
        }

        if (composed.Removed is { } removed)
        {
            OffBoard(text, "Removed (sindri board card restore <card>)", removed);
        }

        if (composed.Finished is { } finished)
        {
            OffBoard(text, string.Create(CultureInfo.InvariantCulture, $"Finished ({composed.FinishedCount}) (sindri board card restore <card>)"), finished);
        }

        return text.Append(CultureInfo.InvariantCulture, $"PRs left behind ({composed.LeftBehind})").ToString();
    }

    private static void OffBoard(StringBuilder text, string heading, IReadOnlyList<BoardCardRow> cards)
    {
        _ = text.AppendLine(heading);
        foreach (var card in cards)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {card.Id.Value}  {card.Title}{(card.IssueKey is null ? string.Empty : " " + card.IssueKey)}  {card.Column}");
        }
    }

    private static string Pr(BoardPrStatus pr) =>
        $"{pr.Pr} {pr.Review}{(pr.Draft ? " draft" : string.Empty)}{(pr.Conflict == true ? " conflict" : string.Empty)}{(pr.Radar is { } radar ? " radar:" + radar : string.Empty)}";
}
