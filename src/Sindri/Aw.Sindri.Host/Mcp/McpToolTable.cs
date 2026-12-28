using System.Collections.Frozen;
using System.Diagnostics;
using Aw.Context.Core;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Toolkits;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The MCP tools, registered explicitly (one row per tool; API P8 appends its sindri_* rows). Low-level handlers rather
/// than the SDK's attribute style, so each input schema is written by hand and every refusal is a tool error carrying its
/// SND code (docs/readiness/aot-spike.md: the attribute style answers bad arguments with a generic message and an unknown
/// tool with a JSON-RPC error).
/// </summary>
internal static class McpToolTable
{
    private static readonly IReadOnlyList<Tool> _tools = [ContextTools.QueryTool, ContextTools.SourcesTool, ContextTools.LensesTool, ConceptTools.Tool, PageTools.Tool, GraphTools.NodeTool, GraphTools.NeighborsTool,
        SindriTools.StatusTool, SindriTools.QueueTool, SindriTools.ItemTool, SindriTools.TimelineTool, SindriTools.PendingDecisionsTool, SindriTools.JobTool, SindriTools.ProjectsTool, SindriTools.RequestTool, SindriTools.HandoffTool, SindriTools.TodosTool, SindriTools.TodoTool, .. BoardTools.All, .. MateTools.All, .. ConnectionTools.All, .. MemoryTools.All, WorkSearchTool.Tool, .. WorkflowReadTools.All, .. WorkflowTools.All, WorkflowAnswerTool.Tool, WorkflowWaitTool.Tool, WorkflowCallTool.Tool, BindAgentTool.Tool, .. ResourceTools.All, .. WorktreeTools.All, PrWaitTool.Tool, .. AgentTools.All, .. ToolkitTools.Management];

    // why: the context and graph tools read one repo's map and the worktree_* tools act on one repo's worktrees (D13); the sindri_* tools answer for every repo, as the same call does for a human; work_search finds only what the session's repo may read, and without one it would answer empty
    private static readonly FrozenSet<string> _repoScoped = FrozenSet.Create(StringComparer.Ordinal,
        ContextTools.Query, ContextTools.Sources, ContextTools.Lenses, ConceptTools.Name, PageTools.Name, GraphTools.Node, GraphTools.Neighbors,
        WorktreeTools.Create, WorktreeTools.List, WorktreeTools.Release, WorkSearchTool.Name);

    /// <summary>
    /// The nine tools the compact surface lists (Executor MCP layer, PR 2): the ones an agent uses every session. Every other tool stays callable by name, so Executor's lazy
    /// discovery (or a prompt that names a tool) still works; only the schema weight of tools/list shrinks.
    /// </summary>
    private static readonly string[] _compactNames = [SindriTools.Status, SindriTools.Queue, SindriTools.Item, SindriTools.Request, SindriTools.Handoff, BindAgentTool.Name, WorktreeTools.Create, WorkflowTools.Run, WorkflowCallTool.Name];

    private static readonly Lazy<IReadOnlyList<Tool>> _compact = new(static () => [.. _compactNames.Select(name => _tools.Single(t => t.Name == name))]);

    /// <summary>The header a loopback Executor sends to index the long tail: 'full' lists every tool whatever the profile's surface says.</summary>
    internal const string CatalogHeader = "X-Sindri-Catalog";

    /// <summary>tools/list: every tool, unless the profile's 'mcp.surface' is 'compact' (a refused call explains itself; context spec §8.6). A call that carries 'X-Sindri-Catalog: full' always gets every tool.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the profile read.</param>
    /// <returns>The listed tools; in full, the static tools then the tools of every running, unpaused toolkit.</returns>
    internal static async ValueTask<ListToolsResult> List(RequestContext<ListToolsRequestParams> request, CancellationToken cancellationToken)
    {
        if (request.Services is { } services && McpEndpointKinds.Of(services) == McpEndpointKind.Mate)
        {
            // the Mate lists the full owner tool surface (all Sindri tools plus running toolkits), never the compact set
            return new ListToolsResult { Tools = [.. _tools.Where(static t => MateToolPolicy.Allows(t.Name)), .. ToolkitTools.Running(services.GetService<IRunningToolkits>())] };
        }

        if (await Compact(request.Services, cancellationToken).ConfigureAwait(false))
        {
            return new ListToolsResult { Tools = [.. _compact.Value] };
        }

        return new ListToolsResult { Tools = [.. _tools, .. ToolkitTools.Running(request.Services?.GetService<IRunningToolkits>())] };
    }

    // why: a profile that cannot be read lists everything, today's behavior, rather than hiding tools on an error
    private static async ValueTask<bool> Compact(IServiceProvider? services, CancellationToken cancellationToken)
    {
        var headers = services?.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers;
        if (headers is not null && string.Equals(headers[CatalogHeader].ToString(), McpProfileSettings.Full, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (services?.GetService<IApprovedProfile>() is not { } approved)
        {
            return false;
        }

        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsSuccess && McpProfileSettings.IsCompact(latest.Value?.Profile.Mcp);
    }

    /// <summary>tools/call: the named tool, or SND-CONTEXT-023.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
    {
        var call = request.Params!;           // why: the SDK sets Params on every tools/call
        var services = request.Services!;     // why: the SDK sets the request's services on every request
        if (McpEndpointKinds.Of(services) == McpEndpointKind.Mate && !MateToolPolicy.Allows(call.Name))
        {
            // why: first of all, so a toolkit tool or a disallowed admin tool never reaches a lookup or a handler
            return ValueTask.FromResult(McpResults.Failure(services, SindriErrors.AuthRefused.With(
                $"'{call.Name}' is not on the Mate orchestrator tool policy (fix: ask the owner, or run from a dedicated admin session)")));
        }

        if (GatewayEndpoint.RepoMismatch(services, call.Arguments) is { } mismatch)
        {
            return ValueTask.FromResult(mismatch);
        }

        if (_tools.All(t => t.Name != call.Name) && ToolkitTools.IsToolkitTool(call.Name))
        {
            return ToolkitTools.Call(services, call.Name, call.Arguments, cancellationToken);
        }

        if (_tools.All(t => t.Name != call.Name))
        {
            return ValueTask.FromResult(McpResults.Failure(services, ContextErrors.McpToolUnknown.With(
                $"'{call.Name}' is not a Sindri MCP tool (fix: tools/list names them)")));
        }

        if (RepoMissing(call.Name, services) is { } refused)
        {
            return ValueTask.FromResult(refused);
        }

        return Route(services, call, cancellationToken);
    }

    // why: the tools that block for minutes are routed here, so Dispatch's table stays within a method's length; work_search is here for the same reason
    private static ValueTask<CallToolResult> Route(IServiceProvider services, CallToolRequestParams call, CancellationToken cancellationToken) => call.Name switch
    {
        WorkSearchTool.Name => WorkSearchTool.Call(services, call.Arguments, cancellationToken),
        PrWaitTool.Name => PrWaitTool.Call(services, call.Arguments, cancellationToken),
        WorkflowWaitTool.Name => WorkflowWaitTool.Call(services, call.Arguments, cancellationToken),
        MateTools.Ask or MateTools.AskGet or MateTools.AskAnswer => MateTools.Call(call.Name, services, call.Arguments, cancellationToken),
        WorkflowCallTool.Name => WorkflowCallTool.Call(services, call.Arguments, cancellationToken),
        _ => Dispatch(services, call, cancellationToken),
    };

    /// <summary>Calls the handler of a known tool.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="call">The tools/call parameters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    private static ValueTask<CallToolResult> Dispatch(IServiceProvider services, CallToolRequestParams call, CancellationToken cancellationToken)
    {
        return call.Name switch
        {
            ContextTools.Query => ContextTools.CallQuery(services, call.Arguments, cancellationToken),
            ContextTools.Sources => ContextTools.CallSources(services, call.Arguments, cancellationToken),
            ContextTools.Lenses => ContextTools.CallLenses(services, call.Arguments, cancellationToken),
            ConceptTools.Name => ConceptTools.Call(services, call.Arguments, cancellationToken),
            PageTools.Name => PageTools.Call(services, call.Arguments, cancellationToken),
            GraphTools.Node => GraphTools.CallNode(services, call.Arguments, cancellationToken),
            GraphTools.Neighbors => GraphTools.CallNeighbors(services, call.Arguments, cancellationToken),
            SindriTools.Status => SindriTools.CallStatus(services, call.Arguments, cancellationToken),
            SindriTools.Queue => SindriTools.CallQueue(services, call.Arguments, cancellationToken),
            SindriTools.Item => SindriTools.CallItem(services, call.Arguments, cancellationToken),
            SindriTools.Timeline => SindriTools.CallTimeline(services, call.Arguments, cancellationToken),
            SindriTools.PendingDecisions => SindriTools.CallPendingDecisions(services, call.Arguments, cancellationToken),
            SindriTools.Job => SindriTools.CallJob(services, call.Arguments, cancellationToken),
            SindriTools.Projects => SindriTools.CallProjects(services, call.Arguments, cancellationToken),
            SindriTools.Request => SindriTools.CallRequest(services, call.Arguments, cancellationToken),
            SindriTools.Handoff => SindriTools.CallHandoff(services, call.Arguments, cancellationToken),
            SindriTools.Todos => SindriTools.CallTodos(services, call.Arguments, cancellationToken),
            SindriTools.Todo => SindriTools.CallTodo(services, call.Arguments, cancellationToken),
            BoardTools.List or BoardTools.Get or BoardTools.PrRadar or BoardTools.Create or BoardTools.SyncLinear or BoardTools.CardGet or BoardTools.CardAddMany or BoardTools.CardUpsert or BoardTools.CardLink or BoardTools.CardMove or BoardTools.CardFinish or BoardTools.CardReopen or BoardTools.CardRemove or BoardTools.CardHandsOff or BoardTools.CardReply or BoardTools.BindingsList or BoardTools.BindingSave or BoardTools.BindingSetState or BoardTools.SettingsUpdate or BoardTools.SetIcon or BoardTools.LayoutUpdate or BoardTools.Archive or BoardTools.AgentWake or BoardTools.AgentGet or BoardTools.CardDetails or BoardTools.RepoList or BoardTools.LinearTeamList or BoardTools.LinearProjectList
                => BoardTools.Call(call.Name, services, call.Arguments, cancellationToken),
            ConnectionTools.List or ConnectionTools.Get or ConnectionTools.Add or ConnectionTools.SignIn or ConnectionTools.Test or ConnectionTools.Remove => ConnectionTools.Call(call.Name, services, call.Arguments, cancellationToken),
            WorkflowAnswerTool.Name => WorkflowAnswerTool.Call(services, call.Arguments, cancellationToken),
            BindAgentTool.Name => BindAgentTool.Call(services, call.Arguments, cancellationToken),
            WorkflowTools.Create or WorkflowTools.ApplyOps or WorkflowTools.Replace or WorkflowTools.Validate or WorkflowTools.Activate or WorkflowTools.Pause or WorkflowTools.Delete or WorkflowTools.Run or WorkflowTools.Test or WorkflowTools.Rerun or WorkflowTools.Cancel or WorkflowTools.ScheduleOnce or WorkflowTools.Docs or WorkflowTools.Blocks
                => WorkflowTools.Call(call.Name, services, call.Arguments, cancellationToken),
            WorkflowReadTools.List or WorkflowReadTools.Get or WorkflowReadTools.Runs or WorkflowReadTools.RunGet => WorkflowReadTools.Call(call.Name, services, call.Arguments, cancellationToken),
            ToolkitTools.List or ToolkitTools.Create or ToolkitTools.Build or ToolkitTools.Start or ToolkitTools.Stop or ToolkitTools.Pause or ToolkitTools.Resume or ToolkitTools.Calls => ToolkitTools.CallManagement(call.Name, services, call.Arguments, cancellationToken),
            ResourceTools.List or ResourceTools.Purge => ResourceTools.Call(call.Name, services, call.Arguments, cancellationToken),
            WorktreeTools.Create or WorktreeTools.List or WorktreeTools.Release => WorktreeTools.Call(call.Name, services, call.Arguments, cancellationToken),
            AgentTools.Start or AgentTools.RemoveWorktree => AgentTools.Call(call.Name, services, call.Arguments, cancellationToken),
            MemoryTools.List => MemoryTools.CallList(services, call.Arguments, cancellationToken),
            MemoryTools.Create => MemoryTools.CallCreate(services, call.Arguments, cancellationToken),
            MemoryTools.Search => MemoryTools.CallSearch(services, call.Arguments, cancellationToken),
            MemoryTools.Write => MemoryTools.CallWrite(services, call.Arguments, cancellationToken),
            MemoryTools.Forget => MemoryTools.CallForget(services, call.Arguments, cancellationToken),
            _ => throw new UnreachableException($"McpToolTable lists '{call.Name}' but has no handler for it"),
        };
    }

    private static CallToolResult? RepoMissing(string tool, IServiceProvider services) =>
        _repoScoped.Contains(tool) && services.GetRequiredService<ICallerContextAccessor>().Current?.Repo is null
            ? McpResults.Failure(services, ContextErrors.McpRepoMissing.With(NoRepo(tool, services)))
            : null;

    // why: the Mate runs in no work repo, so registering one would not help it
    private static string NoRepo(string tool, IServiceProvider services) =>
        string.Equals(tool, WorkSearchTool.Name, StringComparison.Ordinal) && McpEndpointKinds.Of(services) == McpEndpointKind.Mate
            ? "work_search reads one repo's records and the Mate runs in none (fix: use board_pr_radar or board_get)"
            : "the call has no X-Sindri-Repo header, so it has no repo scope (fix: run 'sindri mcp register' in the work repo and use that registration)";
}
