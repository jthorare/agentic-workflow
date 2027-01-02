using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions.Http;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri session bind [--issue &lt;key&gt;] [--pr &lt;pr&gt;] [--card &lt;id&gt;] [--rex-block &lt;id&gt;] [--json] [--no-start]' (boards spec D6): a client of POST /sindri/agents/bind. It binds the calling session and no other (there is no --session flag).
/// The shapes are checked by the service; this verb only splits the flags. Exit 0 bound, 1 not running, 2 refused or invalid.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class BindAgentVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    private const string Usage = "session bind [--issue <key>] [--title <text>] [--pr <pr>] [--card <id>] [--rex-block <id>] [--json] [--no-start]";

    private static readonly HashSet<string> _valued = new(["--issue", "--title", "--pr", "--card", "--rex-block"], StringComparer.Ordinal);

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var parsed = Parse(args);
        if (parsed is null)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var (values, json, noStart) = parsed.Value;
        var down = ensureRunning is null ? null : await ensureRunning(!noStart, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var request = new BindAgentRequest(
            values.GetValueOrDefault("--issue"),
            values.GetValueOrDefault("--pr"),
            values.GetValueOrDefault("--card"),
            values.GetValueOrDefault("--rex-block"),
            values.GetValueOrDefault("--title"));
        var sent = await client.Post<BindAgentRequest, BindAgentResponse>("/sindri/agents/bind", request, ct).ConfigureAwait(false);
        if (sent.IsError)
        {
            return await output.Error(sent.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Raw(sent.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"bound {sent.Value.Value.Session} to {string.Join(", ", new[] { sent.Value.Value.Issue, sent.Value.Value.Pr, sent.Value.Value.Card }.OfType<string>())}", 0).ConfigureAwait(false);
    }

    private static (Dictionary<string, string> Values, bool Json, bool NoStart)? Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var json = false;
        var noStart = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--json", StringComparison.Ordinal))
            {
                json = true;
            }
            else if (string.Equals(args[i], "--no-start", StringComparison.Ordinal))
            {
                noStart = true;
            }
            else if (_valued.Contains(args[i]) && i + 1 < args.Length && !values.ContainsKey(args[i]))
            {
                values[args[i]] = args[++i];
            }
            else
            {
                return null;
            }
        }

        return (values, json, noStart);
    }
}
