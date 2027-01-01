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
    private static readonly HashSet<string> _ended = new(["succeeded", "failed", "cancelled"], StringComparer.Ordinal);
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(500);

    internal static async Task<int> Run(string[] args, WorkflowDesk desk, Output output, CancellationToken ct, TimeSpan? poll = null)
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

        return await Report(output, started.Value.Value.Run.Value, ended.Value, json).ConfigureAwait(false);
    }

    private static async Task<int> Report(Output output, string run, ApiAnswer<GetWorkflowRunResponse> ended, bool json)
    {
        var passed = string.Equals(ended.Value.Status, "succeeded", StringComparison.Ordinal);
        if (json)
        {
            return await output.Raw(ended.Body, passed ? 0 : Failed).ConfigureAwait(false);
        }

        var line = passed ? $"passed {run}" : ended.Value.Error is { } why ? $"{ended.Value.Status} {run}: {why}" : $"{ended.Value.Status} {run}";
        return await output.Text(line + "\n", passed ? 0 : Failed).ConfigureAwait(false);
    }

    // The run's own read until it has ended (succeeded, failed or cancelled); a test never parks, so this ends when the walk does.
    private static async Task<Result<ApiAnswer<GetWorkflowRunResponse>>> Follow(WorkflowDesk desk, string run, TimeSpan poll, CancellationToken ct)
    {
        while (true)
        {
            var read = await desk.Client.Get<GetWorkflowRunResponse>("/sindri/workflow-runs/" + Uri.EscapeDataString(run), ct).ConfigureAwait(false);
            if (read.IsError || _ended.Contains(read.Value.Value.Status))
            {
                return read;
            }

            await Task.Delay(poll, ct).ConfigureAwait(false);
        }
    }

    private sealed class Options
    {
        internal string? Slug { get; set; }

        internal int? Revision { get; set; }

        internal JsonNode? Trigger { get; set; }

        internal bool Json { get; set; }

        internal bool Model { get; set; }

        internal bool Agents { get; set; }
    }

    private static Result<(string Slug, TestWorkflowBody Body, bool Json)> Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var next = Apply(options, args, i);
            if (next.IsError)
            {
                return next.Error;
            }

            i = next.Value;
        }

        return options.Slug is null
            ? Bad<(string Slug, TestWorkflowBody Body, bool Json)>("wf test needs a workflow slug")
            : (options.Slug, new TestWorkflowBody(options.Revision, options.Trigger, TriggerEvent: null, Pins: null, options.Model, options.Agents), options.Json);
    }

    // Takes the argument at i (and its value when it has one); answers the index of the last argument it used.
    private static Result<int> Apply(Options options, string[] args, int i)
    {
        switch (args[i])
        {
            case "--json":
                options.Json = true;
                return i;
            case "--with-model":
                options.Model = true;
                return i;
            case "--with-agents":
                options.Agents = true;
                return i;
            case "--revision":
                return Revision(options, args, i);
            case "--payload":
                return PayloadArgument(options, args, i);
            case var flag when flag.StartsWith('-'):
                return Bad<int>($"'{flag}' isn't an option");
            default:
                if (options.Slug is not null)
                {
                    return Bad<int>($"'{args[i]}' is one argument too many");
                }

                options.Slug = args[i];
                return i;
        }
    }

    private static Result<int> Revision(Options options, string[] args, int i)
    {
        if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1)
        {
            options.Revision = number;
            return i + 1;
        }

        return Bad<int>("'--revision' needs a revision number of 1 or more");
    }

    private static Result<int> PayloadArgument(Options options, string[] args, int i)
    {
        if (i + 1 >= args.Length)
        {
            return Bad<int>("'--payload' needs a JSON object");
        }

        var read = Payload(args[i + 1]);
        if (read.IsError)
        {
            return read.Error;
        }

        options.Trigger = read.Value;
        return i + 1;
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
            return Bad<JsonNode?>($"the payload is not valid JSON: {e.Message}");
        }
    }

    private static Result<T> Bad<T>(string problem) => SindriErrors.InvalidInput.With($"{problem} ({Usage})");
}
