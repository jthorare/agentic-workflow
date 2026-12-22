using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.MintGatewayToken;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri gateway token [--json] [--no-start]': a client of POST /sindri/gateway/tokens, the owner's. Sends the current directory; the control plane scopes the token to the profiled repo that holds it.
/// Prints the token once (plain: the bearer text alone on its own line after a header on stderr-free text; --json: the whole answer). Exit 0 minted, 1 on a refusal (SND-GATEWAY-001 off, SND-GATEWAY-002 no repo, SND-AUTH-002 a session).
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class GatewayTokenVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    private const string Usage = "gateway token [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args is not ["token", .. var flags] || !flags.All(static f => string.Equals(f, "--json", StringComparison.Ordinal) || string.Equals(f, "--no-start", StringComparison.Ordinal)))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!flags.Contains("--no-start"), ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var sent = await client.Post<MintGatewayTokenRequest, MintGatewayTokenResponse>("/sindri/gateway/tokens", new MintGatewayTokenRequest(Directory.GetCurrentDirectory()), ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return flags.Contains("--json")
            ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(sent.Value.Value.Token, 0).ConfigureAwait(false);
    }
}
