using Aw.Kernel;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri mate switch [&lt;agent&gt;] [--model &lt;id&gt;] [--effort &lt;effort&gt;] [--json] [--no-start]' (issue 5696): another agent or model goes on as the Mate, at the end of the running answer.
/// With nothing named, the next agent of the order goes on. Exit 0 switched or waiting for the answer to end, 1 not running or the agent could not start, 2 refused or invalid.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not.</param>
internal sealed class MateSwitchVerb(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
{
    internal const string Usage = "mate switch [<agent>] [--model <id>] [--effort <effort>] [--json] [--no-start]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (Parse(args) is not { } parsed)
        {
            return await output.Error(SindriErrors.InvalidInput.With("usage: sindri " + Usage)).ConfigureAwait(false);
        }

        var (request, json, noStart) = parsed;
        if (await ensureRunning(!noStart, ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var switched = await client.Post<SwitchMateRequest, MateStatus>(SindriRoutes.BoardMateSwitch, request, ct).ConfigureAwait(false);
        if (switched.IsError)
        {
            return await output.Error(switched.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(switched.Value.Body, 0).ConfigureAwait(false) : await output.Text(MateVerbs.Line(switched.Value.Value), 0).ConfigureAwait(false);
    }

    private static (SwitchMateRequest Request, bool Json, bool NoStart)? Parse(string[] args)
    {
        var request = new SwitchMateRequest();
        var (json, noStart) = (false, false);
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json")
            {
                json = true;
            }
            else if (args[i] == "--no-start")
            {
                noStart = true;
            }
            else if (Consume(args, ref i, request) is { } updated)
            {
                request = updated;
            }
            else
            {
                return null;
            }
        }

        return (request, json, noStart);
    }

    private static SwitchMateRequest? Consume(string[] args, ref int index, SwitchMateRequest request) => args[index] switch
    {
        "--model" when request.Model is null && NextValue(args, ref index) is { } model => request with { Model = model },
        "--effort" when request.Effort is null && NextValue(args, ref index) is { } effort => request with { Effort = effort },
        var agent when !agent.StartsWith('-') && request.Provider is null => request with { Provider = agent },
        _ => null,
    };

    private static string? NextValue(string[] args, ref int index) =>
        index + 1 < args.Length && !args[index + 1].StartsWith('-') ? args[++index] : null;
}
