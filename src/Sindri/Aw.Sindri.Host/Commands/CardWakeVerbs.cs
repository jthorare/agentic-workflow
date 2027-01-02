using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.WakeCardAgent;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri board card wake' and 'board card agent' (issue 6030): clients of POST /sindri/agents/wake, /sindri/agents/wake/cancel and
/// GET /sindri/boards/cards/{card}/agent. A person at the CLI speaks as 'owner', an agent session as 'mate'. Exit 0 ok, 1 not running, 2 refused,
/// 3 the delivery could not be proven.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
/// <param name="stdin">Where '--stdin' reads the text from; the default is the console.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console. Piped, 'board card agent' asks for the fenced seat.</param>
internal sealed partial class CardWakeVerbs(
    ControlPlaneClient client,
    Output output,
    Func<bool, CancellationToken, Task<Kernel.Error?>>? ensureRunning = null,
    Func<TextReader>? stdin = null,
    Func<bool>? stdoutIsTerminal = null)
{
    internal const string Usage = "board card wake (<card> | --pr <owner/name#n>) (--text <text> | --stdin) [--repo <repo>] [--agent <claude-code|codex|antigravity> [--seat <n>]] [--request-id <uuid>] [--json] [--no-start]"
        + " | board card wake --cancel <uuid> [--json] [--no-start]"
        + " | board card wake --together [--json] [--no-start]"
        + " | board card agent <card> [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var verb = args.Length > 1 ? args[1] : string.Empty;
        if (BoardCardArgs.Parse([.. args.Skip(2)]) is not { } parsed || !Shaped(verb, parsed))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!parsed.Has("--no-start"), ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        if (string.Equals(verb, "agent", StringComparison.Ordinal))
        {
            return await Seat(parsed, ct).ConfigureAwait(false);
        }

        if (parsed.Has("--together"))
        {
            return await Together(parsed, ct).ConfigureAwait(false);
        }

        return parsed.Value("--cancel") is { } waiting
            ? await Cancel(waiting, parsed, ct).ConfigureAwait(false)
            : await Wake(parsed, ct).ConfigureAwait(false);
    }

    private static bool Shaped(string verb, BoardCardArgs parsed)
    {
        if (string.Equals(verb, "agent", StringComparison.Ordinal))
        {
            return parsed.Words.Count == 1 && parsed.Only("--json", "--no-start");
        }

        // why: these two forms take no card and no text, only their own flag
        if (parsed.Has("--together") || parsed.Value("--cancel") is not null)
        {
            var flag = parsed.Has("--together") ? "--together" : "--cancel";
            return parsed.Words.Count == 0 && parsed.Only(flag, "--json", "--no-start");
        }

        return Sends(parsed);
    }

    private static bool Sends(BoardCardArgs parsed) =>
        parsed.Only("--pr", "--text", "--stdin", "--request-id", "--repo", "--agent", "--seat", "--json", "--no-start")
            && Chooses(parsed)
            && parsed.Words.Count == (parsed.Value("--pr") is null ? 1 : 0)
            && ((parsed.Value("--text") is null) == parsed.Has("--stdin"));

    // why: a chosen agent goes with the number of the seat it was chosen for; for a pull request the verb knows no card to read it from
    private static bool Chooses(BoardCardArgs parsed) => parsed.Value("--seat") is { } seat
        ? parsed.Value("--agent") is not null && Number(seat) is not null
        : parsed.Value("--agent") is null || parsed.Value("--pr") is null;

    private static long? Number(string seat) => long.TryParse(seat, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    // the number '--seat' gives, or the one the card's seat has now; null when no agent is chosen
    private async Task<Kernel.Result<long?>> Seen(BoardCardArgs parsed, CancellationToken ct)
    {
        if (parsed.Value("--agent") is null || parsed.Value("--seat") is not null)
        {
            return parsed.Value("--seat") is { } given ? Number(given) : null;
        }

        var read = await client.GetView<CardAgentSeat>(SeatPath(parsed.Words[0]), ct).ConfigureAwait(false);
        return read.IsError ? read.Error : read.Value.Value.Generation;
    }

    // why: a failed request may still have arrived, and only the same id with the same number is never sent twice; an old number, and an id that belongs to another request, are refused each time
    private static Kernel.Error Again(Kernel.Error error, string id, long? seat)
    {
        if (string.Equals(error.Code, SindriErrors.WakeSeatChanged.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.WakeRequestIdReused.Code, StringComparison.Ordinal))
        {
            return error;
        }

        var number = seat is { } sent ? string.Create(CultureInfo.InvariantCulture, $" --seat {sent}") : string.Empty;
        return error with { Message = $"{error.Message} (to try again without sending it twice, add --request-id {id}{number})" };
    }

    private static string SeatPath(string card) => "/sindri/boards/cards/" + Uri.EscapeDataString(card) + "/agent";

    private async Task<int> Wake(BoardCardArgs parsed, CancellationToken ct)
    {
        var seat = await Seen(parsed, ct).ConfigureAwait(false);
        if (seat.IsError)
        {
            return await output.Error(seat.Error).ConfigureAwait(false);
        }

        var text = parsed.Value("--text") ?? (await (stdin?.Invoke() ?? Console.In).ReadToEndAsync(ct).ConfigureAwait(false)).TrimEnd('\r', '\n');
        var id = parsed.Value("--request-id") ?? Guid.NewGuid().ToString("D");
        var request = new WakeCardAgentRequest(id, await Source(ct).ConfigureAwait(false), text, parsed.Words.Count == 0 ? null : parsed.Words[0], parsed.Value("--pr")) { Repo = parsed.Value("--repo"), Provider = parsed.Value("--agent"), ExpectSeat = seat.Value };
        var sent = await client.Post<WakeCardAgentRequest, WakeCardAgentResponse>("/sindri/agents/wake", request, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(Again(sent.Error, id, seat.Value)).ConfigureAwait(false);
        }

        return await Woken(sent.Value, parsed).ConfigureAwait(false);
    }

    // why: the same token read as the caller headers, so the body never says 'owner' under a session's headers
    private async ValueTask<string> Source(CancellationToken ct) => await client.ResolveSessionReason(ct).ConfigureAwait(false) is null ? "owner" : "mate";

    private async Task<int> Woken(ApiAnswer<WakeCardAgentResponse> sent, BoardCardArgs parsed)
    {
        var woken = sent.Value;
        var code = string.Equals(woken.Text ?? woken.Outcome, "uncertain", StringComparison.Ordinal) ? 3 : 0;
        return parsed.Has("--json")
            ? await output.Raw(sent.Body, code).ConfigureAwait(false)
            : await output.Text($"{woken.Outcome} {woken.Card.Value} {woken.Request}{(woken.Text is null ? string.Empty : "  text " + woken.Text)}{(woken.Note is null ? string.Empty : "  " + woken.Note)}\n", code).ConfigureAwait(false);
    }

    private async Task<int> Cancel(string requestId, BoardCardArgs parsed, CancellationToken ct)
    {
        var answer = await client.Post<CancelCardWakeRequest, CancelCardWakeResponse>("/sindri/agents/wake/cancel", new CancelCardWakeRequest(requestId), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return parsed.Has("--json")
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{answer.Value.Value.Outcome} {answer.Value.Value.Request}\n", 0).ConfigureAwait(false);
    }

    private async Task<int> Seat(BoardCardArgs parsed, CancellationToken ct)
    {
        var fenced = !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        var answer = await client.GetView<CardAgentSeat>(SeatPath(parsed.Words[0]) + (fenced ? "?fence=1" : string.Empty), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var seat = answer.Value.Value;
        return parsed.Has("--json")
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(string.Create(CultureInfo.InvariantCulture, $"{seat.Occupant} {seat.State}{OwnWorkWords.After(seat.BackgroundSince)}  route {seat.Route}  seat {seat.Generation}  waiting {seat.Queued}\n"), 0).ConfigureAwait(false);
    }
}
