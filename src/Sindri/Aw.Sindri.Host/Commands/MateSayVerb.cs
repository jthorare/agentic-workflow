using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate say &lt;text&gt; [--json]' (issue 5668): types one message into the running Mate's conversation. For the owner at a terminal; an agent session is refused.
/// It never starts the control plane: without it no Mate runs. Exit 0 typed, 1 not running, no chat or an uncertain send, 2 refused or invalid.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Names why the control plane isn't running.</param>
internal sealed class MateSayVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
{
    internal const string Usage = "mate say <text> [--json]";

    // why: each run makes a new id, so Sindri can't know a second run for a repeat
    private const string LookFirst = "it may have arrived; look at the conversation before you send it again";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        var json = args.Contains("--json", StringComparer.Ordinal);
        string[] words = [.. args.Where(static a => !string.Equals(a, "--json", StringComparison.Ordinal))];
        if (words is not [{ } text] || text.StartsWith("--", StringComparison.Ordinal))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage + " (quote a text of several words)")).ConfigureAwait(false);
        }

        if (await ensureRunning(false, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var sent = await Say(text, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        var (outcome, uncertain) = (sent.Value.Value.Outcome, string.Equals(sent.Value.Value.Outcome, "uncertain", StringComparison.Ordinal));
        var exit = uncertain ? 1 : 0;
        return json ? await output.Raw(sent.Value.Body, exit).ConfigureAwait(false) : await output.Text(uncertain ? $"mate: {outcome}: {LookFirst}" : "mate: " + outcome, exit).ConfigureAwait(false);
    }

    private async Task<Result<ApiAnswer<MessageMateResponse>>> Say(string text, CancellationToken ct)
    {
        var chat = await client.Get<GetMateMessagesResponse>(MateEndpoints.Messages, ct).ConfigureAwait(false);
        if (chat.IsError)
        {
            return chat.Error;
        }

        if (chat.Value.Value.Conversation is not { } conversation)
        {
            return SindriErrors.MateChatUnavailable.With("nothing was typed (fix: sindri mate status)");
        }

        var body = new MateEndpoints.MessageMateBody(Guid.CreateVersion7().ToString("D"), text, conversation);
        var sent = await client.Post<MateEndpoints.MessageMateBody, MessageMateResponse>(MateEndpoints.Messages, body, ct).ConfigureAwait(false);
        var lost = sent.IsError && (string.Equals(sent.Error.Code, SindriErrors.NotRunning.Code, StringComparison.Ordinal) || string.Equals(sent.Error.Code, SindriErrors.ApiTimeout.Code, StringComparison.Ordinal));
        return lost ? sent.Error with { Message = $"{sent.Error.Message}; {LookFirst}" } : sent;
    }
}
