using AnswerMateAskBody = Aw.Sindri.Contracts.Boards.AnswerMateAskBody;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Projects.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate ask &lt;card&gt; &lt;question&gt; [--id &lt;id&gt;] [--json]' and 'sindri mate answer &lt;id&gt; &lt;answer&gt; [--json]' (issue 6109): a card's agent asks the
/// home Mate once, and the Mate or the owner answers. Neither starts the control plane. Exit 0 answered, 1 not running or no answer yet, 2 refused or invalid.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Names why the control plane isn't running.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console. Piped, both verbs ask for fenced text.</param>
internal sealed class MateAskVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning, Func<bool>? stdoutIsTerminal = null)
{
    internal const string AskUsage = "mate ask <card> <question> [--id <id>] [--json]";
    internal const string AnswerUsage = "mate answer <id> <answer> [--json]";

    internal async Task<int> Ask(string[] args, CancellationToken ct)
    {
        var (words, json) = Split(args);
        var id = words is [_, _, var flag, var given] && string.Equals(flag, "--id", StringComparison.Ordinal) ? given : null;
        if (words is not [var card, var question, .. var rest] || (rest.Length != 0 && id is null))
        {
            return await Refuse(AskUsage).ConfigureAwait(false);
        }

        var body = new AskMateBody(id ?? Guid.CreateVersion7().ToString("D"), card, question);
        return await Send(SindriRoutes.BoardMateAsks, body, json, ct).ConfigureAwait(false);
    }

    internal async Task<int> Answer(string[] args, CancellationToken ct)
    {
        var (words, json) = Split(args);
        return words is [var id, var answer]
            ? await Send("/sindri/mate/asks/" + Uri.EscapeDataString(id) + "/answer", new AnswerMateAskBody(answer), json, ct).ConfigureAwait(false)
            : await Refuse(AnswerUsage).ConfigureAwait(false);
    }

    private static (string[] Words, bool Json) Split(string[] args) =>
        ([.. args.Where(static a => !string.Equals(a, "--json", StringComparison.Ordinal))], args.Contains("--json", StringComparer.Ordinal));

    private Task<int> Refuse(string usage) => output.Error(SindriErrors.InvalidInput.With("usage: sindri " + usage + " (quote a text of several words)"));

    private async Task<int> Send<TBody>(string route, TBody body, bool json, CancellationToken ct)
    {
        if (await ensureRunning(false, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var sent = await client.Post<TBody, MateAskView>(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected ? route : route + "?fence=1", body, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        var view = sent.Value.Value;
        var exit = view.Answer is null ? 1 : 0;
        var line = view.Answer is { } answer
            ? $"ask {view.Id.Value}: {view.Status}\n{answer}"
            : $"ask {view.Id.Value}: no answer yet (wait again with: sindri mate ask {view.Card.Value} <the same question> --id {view.Id.Value})";
        return json ? await output.Raw(sent.Value.Body, exit).ConfigureAwait(false) : await output.Text(line, exit).ConfigureAwait(false);
    }
}
