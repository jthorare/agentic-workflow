using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Features.ArmWorkflowTimer;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf timer &lt;run&gt; --note &lt;text&gt; --key &lt;key&gt; (--in &lt;delay&gt; | --at &lt;time&gt;) [--node &lt;id&gt;] [--item &lt;n&gt;] [--json]': a client of POST /sindri/workflow-runs/{run}/timers.
/// Exit 0 armed, 1 not running, 2 refused or error.
/// </summary>
internal static class WfTimerCommand
{
    private const string Usage = "usage: sindri wf timer <run> --note <text> --key <key> (--in <delay> | --at <time>) [--node <id>] [--item <n>] [--json]";

    internal static async Task<int> Run(string[] args, RecipeDesk desk, Output output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var json = args.Contains("--json", StringComparer.Ordinal);
        var rest = args.Where(static a => a != "--json").ToList();
        var flags = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i + 1 < rest.Count; i += 2)
        {
            flags[rest[i]] = rest[i + 1];
        }

        string[] known = ["--note", "--key", "--in", "--at", "--node", "--item"];
        var item = 0;
        if (rest.Count % 2 != 1 || rest[0].StartsWith('-') || flags.Keys.Any(f => !known.Contains(f, StringComparer.Ordinal))
            || (flags.TryGetValue("--item", out var text) && !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out item)))
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var body = new ArmWorkflowTimerBody(flags.GetValueOrDefault("--note"), flags.GetValueOrDefault("--key"), flags.GetValueOrDefault("--in"), flags.GetValueOrDefault("--at"), flags.GetValueOrDefault("--node"), item);
        var armed = await desk.Client.Post<ArmWorkflowTimerBody, ArmWorkflowTimerResponse>("/sindri/workflow-runs/" + Uri.EscapeDataString(rest[0]) + "/timers", body, ct).ConfigureAwait(false);
        if (armed.IsError)
        {
            return await output.Error(armed.Error).ConfigureAwait(false);
        }

        var timer = armed.Value.Value;
        return json
            ? await output.Raw(armed.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(string.Create(CultureInfo.InvariantCulture, $"{timer.TimerId} {timer.State} {timer.FireAt:O}\n"), 0).ConfigureAwait(false);
    }
}
