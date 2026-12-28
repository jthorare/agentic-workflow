using System.Text;
using System.Text.Json;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowBlocks;
using Aw.Sindri.Features.ListWorkflowRuns;
using Aw.Sindri.Features.ListWorkflows;
using Aw.Sindri.Features.SearchWorkflowDocs;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf list', 'wf show &lt;slug&gt; [--revision &lt;n|latest&gt;]', 'wf runs &lt;slug&gt; [--status S] [--since T] [--until T] [--before R]' and 'wf run-show &lt;run&gt;' (each with --json): clients of GET /sindri/workflows, /sindri/workflows/{slug}, /sindri/workflows/{slug}/runs and
/// /sindri/workflow-runs/{run}. They read the routes and never start the control plane. Exit 0 ok (an empty list included), 1 when Sindri isn't running, 2 on usage or any other error.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="stdoutIsTerminal">Whether a person reads standard output; a run's raw text is fenced when not. Null asks the console.</param>
internal sealed class WfReadVerbs(ControlPlaneClient client, Output output, Func<bool>? stdoutIsTerminal = null)
{
    internal const string ListUsage = "usage: sindri wf list [--json]";
    internal const string ShowUsage = "usage: sindri wf show <slug> [--revision <n|latest>] [--json]";
    internal const string RunsUsage = "usage: sindri wf runs <slug> [--status S] [--since T] [--until T] [--before R] [--json]";
    internal const string BlocksUsage = "usage: sindri wf blocks [--json]";
    internal const string DocsUsage = "usage: sindri wf docs [<question words>] [--page <slug>] [--json]";
    internal const string RunShowUsage = "usage: sindri wf run-show <run> [--json]";

    private static readonly FencePlan _agentText = new("sindri:workflow-run", [new("nodes[].raw"), new("outcome.text")]);
    private static readonly string[] _runsFlags = ["--status", "--since", "--until", "--before"];

    internal async Task<int> List(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var bad = One(args, 0, "wf list", ListUsage);
        if (bad.IsError)
        {
            return await output.Error(bad.Error).ConfigureAwait(false);
        }

        var answer = await client.Get<ListWorkflowsResponse>("/sindri/workflows", ct).ConfigureAwait(false);
        return await Print(answer, args, WfReadText.List, ct).ConfigureAwait(false);
    }

    internal async Task<int> Show(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var (rest, revision, bad) = RevisionOption(args);
        var slug = bad is null ? One(rest, 1, "wf show", ShowUsage) : SindriErrors.InvalidInput.With($"{bad} ({ShowUsage})");
        if (slug.IsError)
        {
            return await output.Error(slug.Error).ConfigureAwait(false);
        }

        // why: the route checks the value (a number or 'latest'), so a bad one gets the same SND-CLI-003 over HTTP, MCP and here
        var answer = await client.Get<GetWorkflowResponse>("/sindri/workflows/" + Uri.EscapeDataString(slug.Value) + UrlQuery.Of([("revision", revision)]), ct).ConfigureAwait(false);
        return await Print(answer, args, WfReadText.Show, ct).ConfigureAwait(false);
    }

    internal async Task<int> Runs(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var read = RunsArgs(args);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var answer = await client.Get<ListWorkflowRunsResponse>("/sindri/workflows/" + Uri.EscapeDataString(read.Value.Slug) + "/runs" + read.Value.Query, ct).ConfigureAwait(false);
        return await Print(answer, args, a => WfReadText.Runs(a, read.Value.Filter), ct).ConfigureAwait(false);
    }

    internal async Task<int> RunShow(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var run = One(args, 1, "wf run-show", RunShowUsage);
        if (run.IsError)
        {
            return await output.Error(run.Error).ConfigureAwait(false);
        }

        var answer = await client.Get<GetWorkflowRunResponse>("/sindri/workflow-runs/" + Uri.EscapeDataString(run.Value), ct).ConfigureAwait(false);
        // why: a run's raw is an agent's own text, its terminal's last lines included, and the sentence of its outcome may be an agent's too,
        //      so whoever reads them through a pipe gets them fenced (#6168, #6358).
        //      A session's answer comes fenced from the server already, and is not wrapped a second time.
        var fence = !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        if (fence && answer.IsSuccess && HoldsAgentText(answer.Value.Value) && !FencedByServer(answer.Value.Body))
        {
            answer = Fenced(answer.Value);
        }

        return await Print(answer, args, WfReadText.Run, ct).ConfigureAwait(false);
    }

    internal async Task<int> Blocks(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var bad = One(args, 0, "wf blocks", BlocksUsage);
        if (bad.IsError)
        {
            return await output.Error(bad.Error).ConfigureAwait(false);
        }

        var answer = await client.Get<ListWorkflowBlocksResponse>("/sindri/workflows/blocks", ct).ConfigureAwait(false);
        return await Print(answer, args, WfReadText.Blocks, ct).ConfigureAwait(false);
    }

    internal async Task<int> Docs(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? page = null;
        var words = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json")
            {
                continue;
            }

            if (args[i] == "--page")
            {
                if (i + 1 >= args.Length)
                {
                    return await output.Error(SindriErrors.InvalidInput.With("'--page' needs a page slug (" + DocsUsage + ")")).ConfigureAwait(false);
                }

                page = args[++i];
            }
            else if (args[i].StartsWith('-'))
            {
                return await output.Error(SindriErrors.InvalidInput.With($"'{args[i]}' isn't an option of wf docs ({DocsUsage})")).ConfigureAwait(false);
            }
            else
            {
                words.Add(args[i]);
            }
        }

        var query = UrlQuery.Of([("question", words.Count == 0 ? null : string.Join(' ', words)), ("page", page)]);
        var answer = await client.Get<SearchWorkflowDocsResponse>("/sindri/workflows/docs" + query, ct).ConfigureAwait(false);
        return await Print(answer, args, WfReadText.Docs, ct).ConfigureAwait(false);
    }

    // why: the server marks each object that holds fenced text; a node has no such member of its own, so agent text can't claim it
    private static bool FencedByServer(ReadOnlyMemory<byte> body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        return (root.TryGetProperty("outcome", out var outcome) && outcome.ValueKind == JsonValueKind.Object && outcome.TryGetProperty(McpFencing.TrustMember, out _))
            || root.GetProperty("nodes").EnumerateArray().Any(static node => node.TryGetProperty(McpFencing.TrustMember, out _));
    }

    private static bool HoldsAgentText(GetWorkflowRunResponse run) => run.Outcome is not null || run.Nodes.Any(static node => node.Raw is not null);

    private static ApiAnswer<GetWorkflowRunResponse> Fenced(ApiAnswer<GetWorkflowRunResponse> answer)
    {
        using var document = JsonDocument.Parse(answer.Body);
        var body = McpFencing.Apply(document.RootElement, _agentText);
        var nodes = answer.Value.Nodes.Select(static node => node.Raw is { } raw ? node with { Raw = UntrustedFence.Wrap(_agentText.Source, author: null, raw) } : node);
        var outcome = answer.Value.Outcome is { } said ? said with { Text = UntrustedFence.Wrap(_agentText.Source, author: null, said.Text) } : null;
        return new ApiAnswer<GetWorkflowRunResponse>(answer.Value with { Nodes = [.. nodes], Outcome = outcome }, Encoding.UTF8.GetBytes(body.GetRawText()));
    }

    private async Task<int> Print<T>(Result<ApiAnswer<T>> answer, string[] args, Func<T, string> text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return args.Contains("--json", StringComparer.Ordinal)
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(text(answer.Value.Value), 0).ConfigureAwait(false);
    }

    /// <summary>Takes '--revision &lt;value&gt;' out of the arguments (#3693).</summary>
    private static (string[] Remaining, string? Revision, string? Bad) RevisionOption(string[] args)
    {
        var at = Array.IndexOf(args, "--revision");
        if (at < 0)
        {
            return (args, null, null);
        }

        if (at + 1 >= args.Length || args[at + 1].StartsWith('-'))
        {
            return (args, null, "'--revision' needs a revision number or 'latest'");
        }

        string[] rest = [.. args[..at], .. args[(at + 2)..]];
        return (rest, args[at + 1], null);
    }

    // why: the four filter flags (#4334) take a value each and go to the route as its query values unchecked; the server refuses what it can't read (SND-GRAPH-134), so the CLI and MCP refuse alike
    private static Result<(string Slug, string Query, string Filter)> RunsArgs(string[] args)
    {
        var values = new string?[_runsFlags.Length];
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var flag = args[i];
            var at = Array.FindIndex(_runsFlags, f => string.Equals(f, flag, StringComparison.Ordinal));
            if (at < 0)
            {
                rest.Add(flag);
                continue;
            }

            if (i + 1 >= args.Length)
            {
                return SindriErrors.InvalidInput.With($"'{flag}' needs a value ({RunsUsage})");
            }

            values[at] = args[++i];
        }

        var slug = One([.. rest], 1, "wf runs", RunsUsage);
        if (slug.IsError)
        {
            return slug.Error;
        }

        // why: an empty value is no filter to the server (RunsFilter.Parse), so it is not named either
        var filter = string.Join(' ', _runsFlags.Zip(values).Where(static f => !string.IsNullOrEmpty(f.Second)).Select(static f => f.First + " " + f.Second));
        (string Slug, string Query, string Filter) read = (slug.Value, UrlQuery.Of([("status", values[0]), ("since", values[1]), ("until", values[2]), ("before", values[3])]), filter);
        return read;
    }

    /// <summary>The verb's positional arguments: exactly <paramref name="count"/> and the optional --json.</summary>
    private static Result<string> One(string[] args, int count, string verb, string usage)
    {
        var rest = args.Where(static a => a != "--json").ToList();
        var flag = rest.Find(static a => a.StartsWith('-'));
        if (flag is not null)
        {
            return SindriErrors.InvalidInput.With($"'{flag}' isn't an option of {verb} ({usage})");
        }

        return rest.Count == count
            ? count == 0 ? string.Empty : rest[0]
            : SindriErrors.InvalidInput.With($"{verb} takes {(count == 0 ? "no argument" : "one argument")} ({usage})");
    }
}
