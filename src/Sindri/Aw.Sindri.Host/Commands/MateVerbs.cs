using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate status|restart [--json] [--no-start]' (Boards PR 8): clients of GET /sindri/mate and POST /sindri/mate/restart. 'status' never starts the control plane; 'restart' does unless --no-start.
/// Exit 0 ok, 1 not running or the Mate could not start (SND-MATE-002/003), 2 refused or invalid.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not.</param>
internal sealed class MateVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
{
    private const string Usage = "mate status|restart [--json] [--no-start] | " + MateWatchVerb.Usage;

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args is ["watch", .. var watch])
        {
            return await new MateWatchVerb(client, output, ensureRunning).Run(watch, ct).ConfigureAwait(false);
        }

        if (Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var (restart, json, noStart) = parsed;
        var down = await ensureRunning(restart && !noStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var answer = restart
            ? await client.Post<object, MateStatus>("/sindri/mate/restart", body: null, ct).ConfigureAwait(false)
            : await client.Get<MateStatus>("/sindri/mate", ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(Line(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private static (bool Restart, bool Json, bool NoStart)? Parse(string[] args)
    {
        if (args is not [{ } verb, .. var rest] || (!string.Equals(verb, "status", StringComparison.Ordinal) && !string.Equals(verb, "restart", StringComparison.Ordinal)) || !rest.All(static a => string.Equals(a, "--json", StringComparison.Ordinal) || string.Equals(a, "--no-start", StringComparison.Ordinal)))
        {
            return null;
        }

        return (string.Equals(verb, "restart", StringComparison.Ordinal), rest.Contains("--json"), rest.Contains("--no-start"));
    }

    private static string Line(MateStatus status) => (status.Attach, string.Equals(status.State, "stopped", StringComparison.Ordinal)) switch
    {
        ({ } attach, false) => $"mate {status.State} (session {status.Session}; attach: {attach})",
        ({ } attach, true) => $"mate stopped (its agent ended; last output: {attach}; start it with: sindri mate restart)",
        _ => $"mate {status.State} (start it with: sindri mate restart)",
    };
}
