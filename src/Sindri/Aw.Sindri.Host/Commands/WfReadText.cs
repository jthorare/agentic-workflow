using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowBlocks;
using Aw.Sindri.Features.ListWorkflowRuns;
using Aw.Sindri.Features.ListWorkflows;
using Aw.Sindri.Features.SearchWorkflowDocs;

namespace Aw.Sindri.Host.Commands;

/// <summary>The text of 'sindri wf list|show|runs|run-show' (without --json). Times print in UTC; a node's prompt and config stay in --json. A run's line 'outcome:' says how the run says it ended, beside its status.</summary>
internal static class WfReadText
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss'Z'";

    internal static string List(ListWorkflowsResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Workflows.Count == 0)
        {
            return "No workflows yet.\n";
        }

        var text = new StringBuilder();
        foreach (var w in answer.Workflows)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{w.Slug.Value}  {w.Name}  {Active(w.ActiveRevision)}  r{w.LatestRevision} saved by {w.ChangedBy} {Time(w.ChangedAt)}\n");
        }

        return text.ToString();
    }

    internal static string Show(GetWorkflowResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{answer.Slug.Value}  {answer.Name}\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"showing r{answer.Revision} ({Active(answer.ActiveRevision)}); newest is r{answer.LatestRevision}, saved by {answer.ChangedBy} {Time(answer.ChangedAt)}\n");
        if (answer.NextRunAt is { } next)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"next run {Time(next)}\n");
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"hash {answer.SpecHash}\n");
        foreach (var node in Items(answer.Spec, "nodes"))
        {
            var title = Word(node, "title");
            _ = text.Append(CultureInfo.InvariantCulture, $"node {Word(node, "id")}  {Word(node, "type")}{(title.Length == 0 ? string.Empty : "  " + title)}\n");
        }

        foreach (var edge in Items(answer.Spec, "edges"))
        {
            var output = Word(edge, "output");
            _ = text.Append(CultureInfo.InvariantCulture, $"edge {Word(edge, "from")} -> {Word(edge, "to")}{(output.Length == 0 ? string.Empty : " (" + output + ")")}\n");
        }

        return text.ToString();
    }

    /// <summary>The runs, a line each, or a sentence when there are none.</summary>
    /// <param name="answer">The route's answer.</param>
    /// <param name="filter">The filter flags as typed ('--status failed'), or empty when none was set.</param>
    /// <returns>The text to print.</returns>
    internal static string Runs(ListWorkflowRunsResponse answer, string filter)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Runs.Count == 0)
        {
            return filter.Length == 0 ? $"No runs of {answer.Slug.Value} yet.\n" : $"No runs of {answer.Slug.Value} match {filter}.\n";
        }

        var text = new StringBuilder();
        foreach (var r in answer.Runs)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{r.Id.Value}  {r.Status}  {r.Trigger}  {Time(r.StartedAt)}{(r.Error is null ? string.Empty : "  " + r.Error)}\n");
        }

        if (answer.More && answer.Next is { } next)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"Older runs: sindri wf runs {answer.Slug.Value} --before {next.Value} (with the same filter flags)\n");
        }

        return text.ToString();
    }

    internal static string Run(GetWorkflowRunResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{answer.Id.Value}  {answer.Status}  started {Time(answer.StartedAt)}{(answer.EndedAt is { } ended ? ", ended " + Time(ended) : string.Empty)}\n");
        if (answer.Error is not null)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"error: {answer.Error}\n");
        }

        _ = text.Append(Outcome(answer.Outcome));
        foreach (var node in answer.Nodes)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"node {node.Node.Value}{(node.ItemIndex == 0 ? string.Empty : "[" + node.ItemIndex.ToString(CultureInfo.InvariantCulture) + "]")}  {node.Status}{Progress(node)}{(node.Truncated ? "  (cut)" : string.Empty)}{(node.Error is null ? string.Empty : "  " + node.Error)}\n");
            if (node.Raw is { } raw && raw.Contains(AgentTerminalText.Heading, StringComparison.Ordinal))
            {
                _ = text.Append("  | ").Append(raw.Replace("\n", "\n  | ", StringComparison.Ordinal)).Append('\n');
            }
        }

        return text.ToString();
    }

    internal static string Blocks(ListWorkflowBlocksResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var text = new StringBuilder();
        foreach (var group in answer.Groups)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{group.Group}\n");
            foreach (var block in group.Blocks)
            {
                var fields = string.Join(", ", block.Config.Select(static f => f.Name + (f.Required ? string.Empty : "?")));
                _ = text.Append(CultureInfo.InvariantCulture, $"  {block.Type}  {block.Title}  config: {(fields.Length == 0 ? "none" : fields)}  outputs: {(block.Outputs.Count == 0 ? "none" : string.Join(", ", block.Outputs.Keys))}{(block.Branches is [var only] && only == "out" ? string.Empty : "  branches: " + string.Join(", ", block.Branches))}\n");
            }
        }

        return text.ToString();
    }

    internal static string Docs(SearchWorkflowDocsResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Page is { } page)
        {
            return page.Text.EndsWith('\n') ? page.Text : page.Text + "\n";
        }

        if (answer.Hits.Count == 0)
        {
            return "No page matches; try other words, or run 'sindri wf docs' to list the pages.\n";
        }

        var text = new StringBuilder();
        foreach (var hit in answer.Hits)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{hit.Slug}  {hit.Title}\n");
        }

        return text.ToString();
    }

    // why: a run answered "stop" ends as succeeded, and only this line says that nothing was built (#6358)
    private static string Outcome(RunOutcome? outcome) => outcome is null
        ? string.Empty
        : $"outcome: {outcome.Kind} (said by {outcome.By}){(outcome.Text.Length == 0 ? string.Empty : "  " + outcome.Text)}\n";

    private static string Active(int? revision) => revision is { } r ? "active r" + r.ToString(CultureInfo.InvariantCulture) : "off";

    private static IEnumerable<JsonObject> Items(JsonNode spec, string list) => spec[list] is JsonArray items ? items.OfType<JsonObject>() : [];

    private static string Word(JsonObject item, string name) => item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;

    private static string Progress(NodeRunView node)
    {
        var ran = node.RunningSeconds is { } seconds ? "  for " + Span(TimeSpan.FromSeconds(seconds)) : string.Empty;
        return node.Activity is not { } activity
            ? ran
            : $"{ran}  ({activity.Doing}{(activity.Since is { } since ? " since " + Time(since) : string.Empty)}{(activity.Worktree is { } worktree ? ", in " + worktree : string.Empty)})";
    }

    private static string Span(TimeSpan span)
    {
        if (span.TotalMinutes < 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalSeconds}s");
        }

        return span.TotalHours < 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalMinutes}m")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}h {span.Minutes}m");
    }

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);
}
