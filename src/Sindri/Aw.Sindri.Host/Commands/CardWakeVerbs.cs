using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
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
internal sealed class CardWakeVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Kernel.Error?>>? ensureRunning = null, Func<TextReader>? stdin = null, Func<bool>? stdoutIsTerminal = null)
{
    internal const string Usage = "board card wake (<card> | --pr <owner/name#n>) (--text <text> | --stdin) [--repo <repo>] [--agent <claude-code|codex|antigravity>] [--request-id <uuid>] [--json] [--no-start]"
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

        if (parsed.Has("--together"))
        {
            return parsed.Words.Count == 0 && parsed.Only("--together", "--json", "--no-start");
        }

        if (parsed.Value("--cancel") is not null)
        {
            return parsed.Words.Count == 0 && parsed.Only("--cancel", "--json", "--no-start");
        }

        return parsed.Only("--pr", "--text", "--stdin", "--request-id", "--repo", "--agent", "--json", "--no-start")
            && parsed.Words.Count == (parsed.Value("--pr") is null ? 1 : 0)
            && ((parsed.Value("--text") is null) == parsed.Has("--stdin"));
    }

    private async Task<int> Wake(BoardCardArgs parsed, CancellationToken ct)
    {
        var text = parsed.Value("--text") ?? (await (stdin?.Invoke() ?? Console.In).ReadToEndAsync(ct).ConfigureAwait(false)).TrimEnd('\r', '\n');
        var id = parsed.Value("--request-id") ?? Guid.NewGuid().ToString("D");
        var request = new WakeCardAgentRequest(id, await Source(ct).ConfigureAwait(false), text, parsed.Words.Count == 0 ? null : parsed.Words[0], parsed.Value("--pr")) { Repo = parsed.Value("--repo"), Provider = parsed.Value("--agent"), ExpectSeat = parsed.Value("--agent") is null ? null : 0 };
        var sent = await client.Post<WakeCardAgentRequest, WakeCardAgentResponse>("/sindri/agents/wake", request, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            // why: a failed request may still have arrived, and only the same id is never sent twice
            return await output.Error(sent.Error with { Message = $"{sent.Error.Message} (to try again without sending it twice, add --request-id {id})" }).ConfigureAwait(false);
        }

        return await Woken(sent.Value, parsed).ConfigureAwait(false);
    }

    // why: the same token read as the caller headers, so the body never says 'owner' under a session's headers
    private async ValueTask<string> Source(CancellationToken ct) => await client.ResolveSessionReason(ct).ConfigureAwait(false) is null ? "owner" : "mate";

    private async Task<int> Woken(ApiAnswer<WakeCardAgentResponse> sent, BoardCardArgs parsed)
    {
        var woken = sent.Value;
        var code = string.Equals(woken.Outcome, "uncertain", StringComparison.Ordinal) ? 3 : 0;
        return parsed.Has("--json")
            ? await output.Raw(sent.Body, code).ConfigureAwait(false)
            : await output.Text($"{woken.Outcome} {woken.Card.Value} {woken.Request}{(woken.Note is null ? string.Empty : "  " + woken.Note)}\n", code).ConfigureAwait(false);
    }

    // the button on Home: the agents that ended at the same moment and were at work
    private async Task<int> Together(BoardCardArgs parsed, CancellationToken ct)
    {
        var read = await client.GetView<GetEndedAgentsResponse>("/sindri/agents/ended-together", ct).ConfigureAwait(false);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        if (read.Value.Value.At is not { } at)
        {
            return parsed.Has("--json")
                ? await output.Raw("""{"cards":[]}"""u8.ToArray(), 0).ConfigureAwait(false)
                : await output.Text("no agents to bring back\n", 0).ConfigureAwait(false);
        }

        var back = await client.Post<BringAgentsBackRequest, BringAgentsBackResponse>("/sindri/agents/bring-back", new BringAgentsBackRequest(at), ct).ConfigureAwait(false);
        if (back.IsError)
        {
            return await output.Error(back.Error).ConfigureAwait(false);
        }

        return parsed.Has("--json")
            ? await output.Raw(back.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Back(back.Value.Value.Cards.Count), 0).ConfigureAwait(false);
    }

    private static string Back(int agents) => agents == 1 ? "1 agent comes back\n" : string.Create(CultureInfo.InvariantCulture, $"{agents} agents come back, a few at a time\n");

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
        var answer = await client.GetView<CardAgentSeat>("/sindri/boards/cards/" + Uri.EscapeDataString(parsed.Words[0]) + "/agent" + (fenced ? "?fence=1" : string.Empty), ct).ConfigureAwait(false);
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
