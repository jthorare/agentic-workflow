using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri wf rerun &lt;run&gt; --from &lt;node&gt; [--input JSON] [--continue] [--json]': a client of POST /sindri/workflow-runs/{run}/rerun. Starts the control plane first, like the other workflow writes. Exit 0 ok, 1 not running, 2 refused or error.</summary>
internal static class WfRerunCommand
{
    private const string Usage = "usage: sindri wf rerun <run> --from <node> [--input JSON] [--continue] [--json]";

    internal static async Task<int> Run(string[] args, WorkflowDesk desk, Output output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var keep = args.Contains("--continue", StringComparer.Ordinal);
        var (run, from, input, json, bad) = Parse([.. args.Where(static a => !string.Equals(a, "--continue", StringComparison.Ordinal))]);
        if (run is null || from is null || bad is not null)
        {
            return await output.Error(SindriErrors.InvalidInput.With((bad ?? "wf rerun needs a run id and --from <node>") + $" ({Usage})")).ConfigureAwait(false);
        }

        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        JsonNode? node;
        try
        {
            node = input is null ? null : JsonNode.Parse(input);
        }
        catch (JsonException e)   // boundary: the flag's text is the owner's typing
        {
            return await output.Error(SindriErrors.GraphBadPayload.With($"the input is not valid JSON: {e.Message}")).ConfigureAwait(false);
        }

        var started = await desk.Client.Post<RerunWorkflowRunBody, RerunWorkflowRunResponse>("/sindri/workflow-runs/" + Uri.EscapeDataString(run) + "/rerun", new RerunWorkflowRunBody(from, node, keep), ct).ConfigureAwait(false);
        if (started.IsError)
        {
            return await output.Error(started.Error).ConfigureAwait(false);
        }

        var answer = started.Value.Value;
        return json
            ? await output.Raw(started.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{answer.Status} {answer.Run.Value} from {answer.Source.Value}: restored {string.Join(", ", answer.Restored)}; running again {string.Join(", ", answer.Rerun)}\n", 0).ConfigureAwait(false);
    }

    private static (string? Run, string? From, string? Input, bool Json, string? Bad) Parse(string[] args)
    {
        string? run = null;
        string? from = null;
        string? input = null;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--from" when i + 1 < args.Length:
                    from = args[++i];
                    break;
                case "--input" when i + 1 < args.Length:
                    input = args[++i];
                    break;
                case "--from" or "--input":
                    return (run, from, input, json, $"'{args[i]}' needs a value");
                case var flag when flag.StartsWith('-'):
                    return (run, from, input, json, $"'{flag}' isn't an option");
                default:
                    if (run is not null)
                    {
                        return (run, from, input, json, $"'{args[i]}' is one argument too many");
                    }

                    run = args[i];
                    break;
            }
        }

        return (run, from, input, json, null);
    }
}
