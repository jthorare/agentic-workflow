using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri session focus-rex &lt;block&gt; [--json] [--no-start]' (boards spec D6): a client of POST /sindri/rex/focus, the owner's. The block id is checked here first, so a flag or a path never leaves the CLI.
/// It starts the control plane unless --no-start. Exit 0 when Rex focused the block, 1 not running, 2 refused or invalid (SND-BOARD-005: Rex can't, use the card's Peek; SND-AUTH-002: not the owner).
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class RexFocusVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    private const string Usage = "session focus-rex <block> [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var flags = args.Where(static a => a.StartsWith("--", StringComparison.Ordinal)).ToList();
        var words = args.Where(static a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        if (words.Count != 1 || !flags.TrueForAll(static f => string.Equals(f, "--json", StringComparison.Ordinal) || string.Equals(f, "--no-start", StringComparison.Ordinal)) || !RexBlockId.IsValid(words[0]))
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage + " (the block id is 1 to 128 of letters, digits, '_', '.', ':' and '-', starting with a letter or digit)")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(!flags.Contains("--no-start"), ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var sent = await client.Post<FocusRexSessionRequest, FocusRexSessionResponse>(SindriRoutes.BoardRexFocus,
            new FocusRexSessionRequest(words[0]), ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return flags.Contains("--json")
            ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"focused {sent.Value.Value.Block} (session {sent.Value.Value.Session})", 0).ConfigureAwait(false);
    }
}
