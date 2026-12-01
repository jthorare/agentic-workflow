using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.TestWorkflow;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf test &lt;slug&gt; [--revision &lt;n&gt;] [--payload JSON] [--with-model] [--with-agents] [--json]' (Workflows page spec §8): a client of POST /sindri/workflows/{slug}/test.
/// It starts the control plane like the other workflow writes, follows the test run until it ends, and exits 0 when it passed, 3 when it ran and failed, 1 when Sindri is not running, 2 when the test was refused or the arguments are wrong.
/// </summary>
internal static class WfTestCommand
{
    private const string Usage = "usage: sindri wf test <slug> [--revision <n>] [--payload JSON] [--with-model] [--with-agents] [--json]";
    private const int Failed = 3;
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(500);

    internal static async Task<int> Run(string[] args, RecipeDesk desk, Output output, CancellationToken ct, TimeSpan? poll = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        var parsed = Parse(args);
        if (parsed.IsError)
        {
            return await output.Error(parsed.Error).ConfigureAwait(false);
        }

        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var (slug, body, json) = parsed.Value;
        var started = await desk.Client.Post<TestWorkflowBody, TestWorkflowResponse>("/sindri/workflows/" + Uri.EscapeDataString(slug) + "/test", body, ct).ConfigureAwait(false);
        if (started.IsError)
        {
            return await output.Error(started.Error).ConfigureAwait(false);
        }

        var ended = await Follow(desk, started.Value.Value.Run.Value, poll ?? _poll, ct).ConfigureAwait(false);
        if (ended.IsError)
        {
            return await output.Error(ended.Error).ConfigureAwait(false);
        }

        var passed = string.Equals(ended.Value.Value.Status, "succeeded", StringComparison.Ordinal);
        if (json)
        {
            return await output.Raw(ended.Value.Body, passed ? 0 : Failed).ConfigureAwait(false);
        }

        var run = started.Value.Value.Run.Value;
        var line = passed ? $"passed {run}" : ended.Value.Value.Error is { } why ? $"{ended.Value.Value.Status} {run}: {why}" : $"{ended.Value.Value.Status} {run}";
        return await output.Text(line + "\n", passed ? 0 : Failed).ConfigureAwait(false);
    }

    // The run's own read until it has ended (succeeded, failed or cancelled); a test never parks, so this ends when the walk does.
    private static async Task<Result<ApiAnswer<GetWorkflowRunResponse>>> Follow(RecipeDesk desk, string run, TimeSpan poll, CancellationToken ct)
    {
        while (true)
        {
            var read = await desk.Client.Get<GetWorkflowRunResponse>("/sindri/workflow-runs/" + Uri.EscapeDataString(run), ct).ConfigureAwait(false);
            if (read.IsError || read.Value.Value.Status is "succeeded" or "failed" or "cancelled")
            {
                return read;
            }

            await Task.Delay(poll, ct).ConfigureAwait(false);
        }
    }

    private static Result<(string Slug, TestWorkflowBody Body, bool Json)> Parse(string[] args)
    {
        string? slug = null;
        int? revision = null;
        JsonNode? trigger = null;
        bool json = false, model = false, agents = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--with-model":
                    model = true;
                    break;
                case "--with-agents":
                    agents = true;
                    break;
                case "--revision" when i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1:
                    revision = number;
                    i++;
                    break;
                case "--revision":
                    return Bad("'--revision' needs a revision number of 1 or more");
                case "--payload" when i + 1 < args.Length:
                    var read = Payload(args[++i]);
                    if (read.IsError)
                    {
                        return read.Error;
                    }

                    trigger = read.Value;
                    break;
                case "--payload":
                    return Bad("'--payload' needs a JSON object");
                case var flag when flag.StartsWith('-'):
                    return Bad($"'{flag}' isn't an option");
                default:
                    if (slug is not null)
                    {
                        return Bad($"'{args[i]}' is one argument too many");
                    }

                    slug = args[i];
                    break;
            }
        }

        return slug is null ? Bad("wf test needs a workflow slug") : (slug, new TestWorkflowBody(revision, trigger, TriggerEvent: null, Pins: null, model, agents), json);
    }

    // The server checks that the payload is an object (SND-GRAPH-106); here it only has to be JSON, so the body can carry it as JSON.
    private static Result<JsonNode?> Payload(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException e)
        {
            return Bad($"the payload is not valid JSON: {e.Message}").Error;
        }
    }

    private static Result<(string Slug, TestWorkflowBody Body, bool Json)> Bad(string problem) => SindriErrors.InvalidInput.With($"{problem} ({Usage})");
}
