using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using BoardCardChange = Aw.Sindri.Contracts.Boards.Http.BoardCardChange;
using BoardCardHistoryRow = Aw.Sindri.Contracts.Boards.Http.BoardCardHistoryRow;
using BoardCardLinkKind = Aw.Sindri.Contracts.Boards.Http.BoardCardLinkKind;
using BoardCardRow = Aw.Sindri.Contracts.Boards.Http.BoardCardRow;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board card add|link|reopen|details|hands-off|move|remove|restore|reply|show' (issue 5247; hands-off and move: boards spec REQ-9; agent parity Ph3d): clients of POST /sindri/board-cards, /board-cards/link,
/// /board-cards/reopen, /board-cards/details, /board-cards/hands-off, /board-cards/move, /board-cards/archive, /boards/cards/{card}/reply and GET /sindri/board-cards/{card}. 'hands-off --on' exits 1 when a run of the card could not be cancelled. Both the owner
/// and an authenticated agent session may run every card verb (no caller gets SND-AUTH-002); 'show' is fenced when stdout isn't a terminal unless --no-fence. They start the
/// control plane unless --no-start; inside an agent session they never do. A write prints the card's line; --json prints the answer. Exit 0 ok, 1 not running, 2 refused.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console.</param>
/// <param name="stdin">Where 'card reply --stdin' reads the reply from; the default is the console.</param>
internal sealed class BoardCardVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null, Func<TextReader>? stdin = null)
{
    internal const string Usage = "board card add <board> --title <text> [--linear-issue <id>] [--key <issueKey>] [--workspace <name>] [--local-key <key>] [--column <column>] [--json] [--no-start]"
        + " | board card link <card> (--pr <owner/name#n> | --run <id> | --session <id> | --branch <owner/name:branch> | --evidence <ref>) [--primary] [--from <text>] [--version <n>] [--json] [--no-start]"
        + " | board card reopen <card> --reason <text> [--revert-pr <owner/name#n>] [--version <n>] [--json] [--no-start]"
        + " | board card details <card> [--notes <text>] [--priority <p>] [--due <date>] [--labels <text>] [--json] [--no-start]"
        + " | board card hands-off <card> (--on | --off) [--version <n>] [--json] [--no-start]"
        + " | board card move <card> --column <column> [--version <n>] [--json] [--no-start]"
        + " | board card remove <card> [--version <n>] [--json] [--no-start]"
        + " | board card restore <card> [--version <n>] [--json] [--no-start]"
        + " | board card reply <card> (--text <text> | --stdin) [--reply-id <uuid>] [--json] [--no-start]"
        + " | board card reply <card> --release <uuid> [--json] [--no-start]"
        + " | board card show <card> [--json] [--fence | --no-fence] [--no-start]";

    private static readonly (string Flag, BoardCardLinkKind Kind)[] _kinds =
        [("--pr", BoardCardLinkKind.Pr), ("--run", BoardCardLinkKind.Run), ("--session", BoardCardLinkKind.Session), ("--branch", BoardCardLinkKind.Branch), ("--evidence", BoardCardLinkKind.Evidence)];

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var verb = args.Length > 0 ? args[0] : string.Empty;
        if (BoardCardArgs.Parse([.. args.Skip(1)]) is not { Words.Count: 1 } parsed || !Shaped(verb, parsed))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!parsed.Has("--no-start"), ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        return verb switch
        {
            "add" => await Write(SindriRoutes.BoardCards, new UpsertBoardCardRequest(parsed.Words[0], parsed.Value("--title") ?? string.Empty,
                parsed.Value("--linear-issue"), parsed.Value("--key"),
                parsed.Value("--workspace"), parsed.Value("--local-key"), parsed.Value("--column")), parsed, ct).ConfigureAwait(false),
            "link" => await Write(SindriRoutes.BoardCardLink, Link(parsed), parsed, ct).ConfigureAwait(false),
            "reopen" => await Write("/sindri/board-cards/reopen", new ReopenBoardCardRequest(parsed.Words[0], parsed.Value("--reason") ?? string.Empty, parsed.Value("--revert-pr"), Version(parsed)), parsed, ct).ConfigureAwait(false),
            "details" => await Write(SindriRoutes.BoardCardDetails, new SetBoardCardDetailsRequest(parsed.Words[0], parsed.Value("--notes"),
                parsed.Value("--priority"), parsed.Value("--due"), parsed.Value("--labels")), parsed, ct).ConfigureAwait(false),
            "hands-off" => await HandsOff(parsed, ct).ConfigureAwait(false),
            "move" => await Write(SindriRoutes.BoardCardMove, new MoveBoardCardRequest(parsed.Words[0], parsed.Value("--column") ?? string.Empty,
                Version(parsed)), parsed, ct).ConfigureAwait(false),
            "remove" or "restore" => await Write(SindriRoutes.BoardCardArchive, new ArchiveBoardCardRequest(parsed.Words[0],
                string.Equals(verb, "remove", StringComparison.Ordinal), Version(parsed)), parsed, ct).ConfigureAwait(false),
            "reply" => await Reply(parsed, ct).ConfigureAwait(false),
            _ => await Show(parsed, ct).ConfigureAwait(false),
        };
    }

    // each verb's own flags, the one link kind and a whole-number version
    private static bool Shaped(string verb, BoardCardArgs parsed) => verb switch
    {
        "add" => parsed.Only("--title", "--linear-issue", "--key", "--workspace", "--local-key", "--column", "--json", "--no-start") && parsed.Value("--title") is not null,
        "link" => LinkShaped(parsed),
        "reopen" => parsed.Only("--reason", "--revert-pr", "--version", "--json", "--no-start") && parsed.Value("--reason") is not null && VersionOk(parsed),
        "details" => parsed.Only("--notes", "--priority", "--due", "--labels", "--json", "--no-start"),
        "hands-off" => HandsOffShaped(parsed),
        "move" => parsed.Only("--column", "--version", "--json", "--no-start") && parsed.Value("--column") is not null && VersionOk(parsed),
        "remove" or "restore" => parsed.Only("--version", "--json", "--no-start") && VersionOk(parsed),
        "reply" => ReplyShaped(parsed),
        "show" => ShowShaped(parsed),
        _ => false,
    };

    private static bool LinkShaped(BoardCardArgs parsed) =>
        parsed.Only("--pr", "--run", "--session", "--branch", "--evidence", "--primary", "--from", "--version", "--json", "--no-start")
        && _kinds.Where(k => parsed.Value(k.Flag) is not null).Take(2).Count() == 1 && VersionOk(parsed);

    private static bool HandsOffShaped(BoardCardArgs parsed) =>
        parsed.Only("--on", "--off", "--version", "--json", "--no-start") && parsed.Has("--on") != parsed.Has("--off") && VersionOk(parsed);

    private static bool ReplyShaped(BoardCardArgs parsed) => parsed.Value("--release") is not null
        ? parsed.Only("--release", "--json", "--no-start")
        : parsed.Only("--text", "--stdin", "--reply-id", "--json", "--no-start") && (parsed.Value("--text") is not null) != parsed.Has("--stdin");

    private static bool ShowShaped(BoardCardArgs parsed) =>
        parsed.Only("--json", "--no-start", "--fence", "--no-fence") && !(parsed.Has("--fence") && parsed.Has("--no-fence"));

    private static bool VersionOk(BoardCardArgs parsed) => parsed.Value("--version") is null || Version(parsed) is > 0;

    private static long? Version(BoardCardArgs parsed) =>
        long.TryParse(parsed.Value("--version"), NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : null;

    private static LinkBoardCardRequest Link(BoardCardArgs parsed)
    {
        var (flag, kind) = _kinds.First(k => parsed.Value(k.Flag) is not null);
        return new LinkBoardCardRequest(parsed.Words[0], kind, parsed.Value(flag) ?? string.Empty, parsed.Has("--primary"), parsed.Value("--from"), Version(parsed));
    }

    private async Task<int> Write<TRequest>(string route, TRequest request, BoardCardArgs parsed, CancellationToken ct)
    {
        var answer = await client.Post<TRequest, BoardCardResponse>(route, request, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var written = answer.Value.Value;
        return parsed.Has("--json")
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{(written.Changed ? "wrote" : "unchanged")} {Line(written.Card)}\n{(written.Warning is { } warning ? $"warning: {warning}\n" : string.Empty)}", 0).ConfigureAwait(false);
    }

    // hands-off on also cancels the card's runs: the line says how many, and a run it could not cancel is exit 1 with the way to finish
    private async Task<int> HandsOff(BoardCardArgs parsed, CancellationToken ct)
    {
        var answer = await client.Post<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse>(SindriRoutes.BoardCardHandsOff,
            new SetBoardCardHandsOffRequest(parsed.Words[0], parsed.Has("--on"), Version(parsed)), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var written = answer.Value.Value;
        var code = written.StillRunning.Count > 0 || written.Unread is not null ? 1 : 0;
        return parsed.Has("--json") ? await output.Raw(answer.Value.Body, code).ConfigureAwait(false) : await output.Text(HandsOffText(written), code).ConfigureAwait(false);
    }

    private static string HandsOffText(BoardCardHandsOffResponse written)
    {
        var card = written.Card;
        var text = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"{(written.Changed ? "wrote" : "unchanged")} {Line(card)}  hands-off {(card.HandsOff ? "on" : "off")}");
        foreach (var run in written.Cancelled)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"cancelled {run.Value}");
        }

        foreach (var left in written.StillRunning)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"still running {left.Run.Value}: {left.Code} {left.Message} (fix: sindri wf cancel {left.Run.Value})");
        }

        if (written.Unread is { } unread)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"the card's runs could not be listed: {unread}");
        }

        if (written.StillRunning.Count > 0 || written.Unread is not null)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"The card is hands-off and nothing new starts on it. Run this again to cancel what is left: sindri board card hands-off {card.Id.Value} --on");
        }

        return text.ToString();
    }

    // the card is read first for its version and target; a send is never retried here, and repeating --reply-id never sends twice
    private async Task<int> Reply(BoardCardArgs parsed, CancellationToken ct)
    {
        var card = "/sindri/boards/cards/" + Uri.EscapeDataString(parsed.Words[0]) + "/reply";
        if (parsed.Value("--release") is { } outstanding)
        {
            var released = await client.Post<ReleaseCardReplyBody, ReplyToCardResponse>(card + "/release", new ReleaseCardReplyBody(outstanding),
                ct).ConfigureAwait(false);
            return released.IsError
                ? await output.Error(released.Error).ConfigureAwait(false)
                : await Sent(released.Value.Body, released.Value.Value, parsed).ConfigureAwait(false);
        }

        var text = parsed.Value("--text") ?? (await (stdin?.Invoke() ?? Console.In).ReadToEndAsync(ct).ConfigureAwait(false)).TrimEnd('\r', '\n');
        var read = await client.GetView<GetBoardCardResponse>("/sindri/board-cards/" + Uri.EscapeDataString(parsed.Words[0]), ct).ConfigureAwait(false);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        return await Send(parsed, card, text, read.Value.Value, ct).ConfigureAwait(false);
    }

    private async Task<int> Send(BoardCardArgs parsed, string card, string text, GetBoardCardResponse detail, CancellationToken ct)
    {
        var id = parsed.Value("--reply-id") ?? Guid.NewGuid().ToString("D");

        // a replay of a recorded id answers from the record, so it needs no live target
        var target = detail.Reply?.Target ?? "replay";
        if (parsed.Value("--reply-id") is null && detail.Reply is not { Availability: "ready" })
        {
            return await output.Error(NoDestination(detail)).ConfigureAwait(false);
        }

        var sent = await client.Post<ReplyToCardBody, ReplyToCardResponse>(card, new ReplyToCardBody(id, text, detail.Card.Version,
            target), ct).ConfigureAwait(false);
        return sent.IsError
            ? await output.Error(sent.Error with { Message = sent.Error.Message + BoardCardReplyAdvice.For(sent.Error, id) }).ConfigureAwait(false)
            : await Sent(sent.Value.Body, sent.Value.Value, parsed).ConfigureAwait(false);
    }

    private static Error NoDestination(GetBoardCardResponse detail) =>
        SindriErrors.InvalidInput.With($"nothing was sent: {detail.Reply?.Reason ?? "no destination"}{Opt(" (outstanding reply ", detail.Reply?.PendingReplyId?.Value, ")")}");

    // exit 3: the delivery could not be proven
    private async Task<int> Sent(ReadOnlyMemory<byte> body, ReplyToCardResponse sent, BoardCardArgs parsed)
    {
        var code = string.Equals(sent.Outcome, "uncertain", StringComparison.Ordinal) ? 3 : 0;
        return parsed.Has("--json")
            ? await output.Raw(body, code).ConfigureAwait(false)
            : await output.Text($"{sent.Outcome} {sent.ReplyId.Value}{Opt(" to ", sent.To)}\n", code).ConfigureAwait(false);
    }

    private async Task<int> Show(BoardCardArgs parsed, CancellationToken ct)
    {
        var fenced = parsed.Has("--fence") || (!parsed.Has("--no-fence") && !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected));
        var answer = await client.GetView<GetBoardCardResponse>("/sindri/board-cards/" + Uri.EscapeDataString(parsed.Words[0]) + (fenced ? "?fence=1" : string.Empty), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var read = answer.Value.Value;
        var code = read.AsOf.Stalled || read.AsOf.Rebuilding ? 1 : 0;
        return parsed.Has("--json") ? await output.Raw(answer.Value.Body, code).ConfigureAwait(false) : await output.Text(Text(read) + "\n", code).ConfigureAwait(false);
    }

    private static string Line(BoardCardRow card) => string.Create(CultureInfo.InvariantCulture,
        $"{card.Id.Value}  v{card.Version}  {card.Column}  {card.Title}{Opt("  ", card.IssueKey)}{Opt("  ", card.PrimaryPr)}");

    private static string Text(GetBoardCardResponse read)
    {
        var text = Header(read.Card);
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"links ({read.Links.Count})");
        foreach (var link in read.Links)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {link.Kind} {link.Reference}{(link.Primary ? "  primary" : string.Empty)}  {link.At:u}{Opt("  from ", link.From)}");
        }

        _ = text.AppendLine(CultureInfo.InvariantCulture, $"history ({read.History.Count})");
        foreach (var line in read.History)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {line.At:u}  {Words(line)}  by {line.Actor}");
        }

        _ = text.AppendLine(CultureInfo.InvariantCulture, $"replies ({read.Replies.Count}){(read.Reply is { } state ? "  next: " + state.Availability + Opt(" via ", state.Route) + Opt(" to ", state.Agent) + Opt("  ", state.Reason) + Opt("  outstanding ", state.PendingReplyId?.Value) : string.Empty)}");
        foreach (var reply in read.Replies.Reverse())
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {reply.At:u}  {reply.Caller}: {reply.Text}");
        }

        return text.ToString().TrimEnd();
    }

    // the card's line, its board, its source, its last reopen and its open conflicts
    private static StringBuilder Header(BoardCardRow card)
    {
        var text = new StringBuilder().AppendLine(Line(card));
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"board {card.Board.Value}{(card.HandsOff ? "  hands-off" : string.Empty)}{(card.Removed ? "  removed from the board" : string.Empty)}");
        _ = text.AppendLine(card.Source is { } source ? $"source {source.Kind} {source.Identity}{Opt(" (", source.Workspace, ")")}" : "source none (a card recorded before sources)");
        if (card.Reopened is { } reopened)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"reopened {reopened.At:u}  {reopened.Reason}");
        }

        foreach (var conflict in card.Conflicts ?? [])
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"conflict {conflict.Target} is held by the card {conflict.HeldBy.Value} (SND-CARD-001)");
        }

        return text;
    }

    private static string Opt(string before, string? value, string after = "") => value is null ? string.Empty : before + value + after;

    internal static string Words(BoardCardHistoryRow line) => line.Change switch
    {
        BoardCardChange.ProofRecorded => "proof recorded",
        BoardCardChange.Added => $"added in {line.Column}: {line.Title}",
        BoardCardChange.Updated when line.Reason is { } said => said,
        BoardCardChange.Updated => $"title or key changed: {line.Title}{Opt(" ", line.IssueKey)}",
        BoardCardChange.Linked => $"linked {line.Target}{Opt(" from ", line.From)}",
        BoardCardChange.Primary => $"primary PR {Opt(string.Empty, PrimaryTarget(line.Target))}{Opt(line.Target is null ? "taken away, was " : ", replaced ", line.Replaced)}",
        BoardCardChange.LinkConflict => $"link refused: {line.Target} is held by the card {line.HeldBy?.Value}",
        BoardCardChange.Reopened => $"reopened in {line.Column}: {line.Reason}",
        BoardCardChange.Moved => $"moved to {line.Column}{Opt(" by ", line.From)}",
        BoardCardChange.HandsOff => "hands-off " + line.HandsOff + Opt("; ", line.Reason),
        BoardCardChange.Removed => "removed from the board",
        BoardCardChange.Restored => "restored" + Opt("; ", line.Reason),
        BoardCardChange.AutoMove => line.Reason ?? string.Empty,
        _ => throw new ArgumentOutOfRangeException(nameof(line), line.Change, "not a card change"),
    };

    // an unfenced PR target strips its 'pr:' prefix; a fenced value (<untrusted ...>pr:...</untrusted>) stays intact so the fence tag is never sliced
    private static string? PrimaryTarget(string? target) =>
        target is null ? null : target.StartsWith("pr:", StringComparison.Ordinal) ? BoardCardTarget.Reference(target) : target;
}
