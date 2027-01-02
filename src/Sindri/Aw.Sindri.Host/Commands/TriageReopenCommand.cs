using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Workflows.Http;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri triage reopen &lt;key&gt; [--json]': a client of POST /sindri/triage/{key}/reopen. The owner puts a held question back for triage and clears triage to answer it; the key is the question's Needs-you row id
/// ('question:&lt;run&gt;:&lt;node&gt;'). Starts the control plane first, like the other writes. Exit 0 reopened, 1 not running, 2 refused (SND-AUTH-002, SND-TRIAGE-002, -003, -004) or error.
/// </summary>
internal static class TriageReopenCommand
{
    private const string Usage = "usage: sindri triage reopen <key> [--json]";

    internal static async Task<int> Run(string[] args, WorkflowDesk desk, Output output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var json = args.Contains("--json", StringComparer.Ordinal);
        if (args.Where(static a => a != "--json").ToList() is not [{ } key] || key.StartsWith('-'))
        {
            return await output.Error(SindriErrors.InvalidInput.With($"triage reopen needs one question key ({Usage})")).ConfigureAwait(false);
        }

        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var reopened = await desk.Client.Post<RunWorkflowBody, ReopenTriageResponse>("/sindri/triage/" + Uri.EscapeDataString(key) + "/reopen", body: null, ct).ConfigureAwait(false);
        if (reopened.IsError)
        {
            return await output.Error(reopened.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Raw(reopened.Value.Body, 0).ConfigureAwait(false)
            : await output.Text($"{reopened.Value.Value.Key} is open for triage again\n", 0).ConfigureAwait(false);
    }
}
