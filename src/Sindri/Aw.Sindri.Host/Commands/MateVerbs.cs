using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Projects.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate status [--json] [--no-start]' and 'sindri mate restart [--fresh] [--json] [--no-start]' (Boards PR 8): clients of GET /sindri/mate and POST /sindri/mate/restart. 'status' never starts the control plane; 'restart' does unless --no-start.
/// 'restart' resumes the Mate's last conversation when it can; '--fresh' begins a new one (issue 5966).
/// Exit 0 ok, 1 not running or the Mate could not start (SND-MATE-002/003), 2 refused or invalid.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal, for 'ask' and 'answer'; the default asks the console.</param>
internal sealed class MateVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning, Func<bool>? stdoutIsTerminal = null)
{
    private const string Usage = "mate status [--json] [--no-start] | mate restart [--fresh] [--json] [--no-start] | " + MateSwitchVerb.Usage + " | " + MateSayVerb.Usage + " | " + MateAskVerb.AskUsage + " | " + MateAskVerb.AnswerUsage + " | " + MateWatchVerb.Usage;

    internal Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args switch
        {
            ["watch", .. var watch] => new MateWatchVerb(client, output, ensureRunning).Run(watch, ct),
            ["switch", .. var chosen] => new MateSwitchVerb(client, output, ensureRunning).Run(chosen, ct),
            ["say", .. var say] => new MateSayVerb(client, output, ensureRunning).Run(say, ct),
            ["ask", .. var ask] => new MateAskVerb(client, output, ensureRunning, stdoutIsTerminal).Ask(ask, ct),
            ["answer", .. var answered] => new MateAskVerb(client, output, ensureRunning, stdoutIsTerminal).Answer(answered, ct),
            _ => StatusOrRestart(args, ct),
        };
    }

    private async Task<int> StatusOrRestart(string[] args, CancellationToken ct)
    {
        if (Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var (restart, json, noStart, fresh) = parsed;
        var down = await ensureRunning(restart && !noStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var answer = restart
            ? await client.Post<object, MateStatus>(fresh ? "/sindri/mate/restart?fresh=true" : SindriRoutes.BoardMateRestart, body: null, ct).ConfigureAwait(false)
            : await client.Get<MateStatus>(SindriRoutes.BoardMate, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(Line(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private static (bool Restart, bool Json, bool NoStart, bool Fresh)? Parse(string[] args)
    {
        if (args is not [{ } verb, .. var rest] || (!string.Equals(verb, "status", StringComparison.Ordinal) && !string.Equals(verb, "restart", StringComparison.Ordinal)))
        {
            return null;
        }

        var restart = string.Equals(verb, "restart", StringComparison.Ordinal);
        string[] known = restart ? ["--json", "--no-start", "--fresh"] : ["--json", "--no-start"];
        return rest.All(a => known.Contains(a, StringComparer.Ordinal)) ? (restart, rest.Contains("--json"), rest.Contains("--no-start"), rest.Contains("--fresh")) : null;
    }

    internal static string Line(MateStatus status) => (status.Attach, string.Equals(status.State, "stopped", StringComparison.Ordinal)) switch
    {
        ({ } attach, false) => $"mate {status.State} (session {status.Session}; attach: {attach})" + (status.Note is { } note ? "\n" + note : string.Empty),
        ({ } attach, true) => $"mate stopped (its agent ended; last output: {attach}; start it with: sindri mate restart)",
        _ => $"mate {status.State} (start it with: sindri mate restart)",
    };
}
