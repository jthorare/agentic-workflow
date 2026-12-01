using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Features.ConnectMessages;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri messages connect [--manifest] [--json]' (messages spec §5.1, §8.4). '--manifest' prints the Release 1 Slack app manifest and its prefilled
/// "create app" link; it is local and needs no control plane. 'connect' is the owner's only: a session is refused (SND-AUTH-002) before the prompt; the
/// token is read at a no-echo prompt (never a flag or a variable), checked by prefix here (SND-MSG-030, no call made) and sent in the body of
/// POST /sindri/messages/connect. Exit 0 connected, 1 for the codes the owner can fix or retry (messages spec §10), 2 for the rest.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane, or names why not.</param>
/// <param name="prompts">The no-echo prompt.</param>
/// <param name="caller">Who this CLI calls as.</param>
internal sealed class MessagesConnectVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning, ISecretPrompts prompts, CallerHeaders caller)
{
    private const string Usage = "messages connect [--manifest] [--json]";
    private const string Route = "/sindri/messages/connect";

    // The §10 codes the owner can fix or retry: the CLI exits 1 for them, 2 for the rest.
    private static readonly HashSet<string> _retryable = new(
        ["SND-MSG-001", "SND-MSG-002", "SND-MSG-003", "SND-MSG-004", "SND-MSG-005", "SND-MSG-006", "SND-MSG-007", "SND-MSG-008", "SND-MSG-019", "SND-MSG-021", "SND-MSG-023", "SND-MSG-024", "SND-MSG-028", "SND-MSG-032", "SND-MSG-033"],
        StringComparer.Ordinal);

    internal async Task<int> Run(string[] args, CancellationToken ct) => args switch
    {
        ["connect", "--manifest", .. var rest] when Flags(rest) is { } json => await Manifest(json).ConfigureAwait(false),
        ["connect", .. var rest] when Flags(rest) is { } json => await Connect(json, ct).ConfigureAwait(false),
        _ => await output.Error(SindriErrors.UnknownVerb.With($"'messages {string.Join(' ', args)}' is not a messages command: {Usage}")).ConfigureAwait(false),
    };

    private static bool? Flags(string[] rest) => rest switch
    {
        [] => false,
        ["--json"] => true,
        _ => null,
    };

    private Task<int> Manifest(bool json) => json
        ? output.Json(new ConnectMessagesResponse(Connection: null, Workspace: null, User: null, MessagesManifest.Yaml), 0)
        : output.Text(
            "Create the Slack app from this manifest (user scopes only, read-only):\n\n" + MessagesManifest.Yaml
            + "\nOpen this link to create it with the manifest filled in:\n  " + MessagesManifest.CreateAppLink.AbsoluteUri + "\n"
            + "If the link does not fill it in: " + MessagesManifest.AppsUrl + ", Create New App, From a manifest, paste the YAML above.\n"
            + "Then Install to Workspace, open OAuth & Permissions, copy the User OAuth Token, and run: sindri messages connect\n", 0);

    private async Task<int> Connect(bool json, CancellationToken ct)
    {
        if (await ensureRunning(arg1: true, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        if (await caller.Resolve(ct).ConfigureAwait(false) is { } reason)
        {
            return await output.Error(SindriErrors.AuthRefused.With($"messages connect is for the person at the keyboard, and this is {reason} (fix: run it from your own terminal)")).ConfigureAwait(false);
        }

        if (!prompts.Interactive)
        {
            return await output.Error(SindriErrors.InvalidInput.With("messages connect reads the token at a terminal prompt, and this has no terminal (fix: run it from your own terminal)")).ConfigureAwait(false);
        }

        var typed = await prompts.AskSecret("Slack User OAuth Token (OAuth & Permissions, User Token section; not shown): ", ct).ConfigureAwait(false);
        var token = SlackUserToken.Check(typed?.Trim());
        if (token.IsError)
        {
            return await Failed(token.Error).ConfigureAwait(false);
        }

        var answer = await client.Post<ConnectMessagesRequest, ConnectMessagesResponse>(Route, new ConnectMessagesRequest(token.Value, Manifest: false), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await Failed(answer.Error).ConfigureAwait(false);
        }

        var connected = answer.Value.Value;
        return json
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"Connected Slack workspace {connected.Workspace} as {connected.User}; the token is stored under {connected.Connection}.\nCheck it any time: sindri connection test {connected.Connection}\n", 0).ConfigureAwait(false);
    }

    /// <summary>The exit code for a failure (messages spec §10): 1 for a code the owner can fix or retry, else what <see cref="Output.Error"/> chose.</summary>
    /// <param name="error">The failure.</param>
    /// <param name="printed">The code Output.Error returned (1 for 'not running', 2 for the rest).</param>
    /// <returns>The exit code.</returns>
    internal static int Exit(Error error, int printed) => _retryable.Contains(error.Code) ? 1 : printed;

    private async Task<int> Failed(Error error) => Exit(error, await output.Error(error).ConfigureAwait(false));
}
