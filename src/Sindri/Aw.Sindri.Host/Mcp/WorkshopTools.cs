using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The six 'workshop_*' agent MCP tools ('workshop_map', 'workshop_evidence', 'workshop_capsule',
/// 'workshop_compare', 'workshop_run', 'workshop_result'). All reads enforce default-off
/// 'workshop_agent_read' authorization through <see cref="WorkshopToolAuth"/> (refusing with 'SND-WORKSHOP-016' until opted in).
/// </summary>
internal static class WorkshopTools
{
    /// <summary>workshop_map's name.</summary>
    internal const string Map = "workshop_map";

    /// <summary>workshop_evidence's name.</summary>
    internal const string Evidence = "workshop_evidence";

    /// <summary>workshop_capsule's name.</summary>
    internal const string Capsule = "workshop_capsule";

    /// <summary>workshop_compare's name.</summary>
    internal const string Compare = "workshop_compare";

    /// <summary>workshop_run's name.</summary>
    internal const string Run = "workshop_run";

    /// <summary>workshop_result's name.</summary>
    internal const string Result = "workshop_result";

    private const string BoardPropDescription = "Optional board id or name; defaults to caller scope and refuses cross-board access";

    private static Tool MapTool { get; } = new()
    {
        Name = Map,
        Description = "Read the scrubbed Workshop World Graph routes, facts, and commit snapshots for this board. Requires per-repo workshop_agent_read opt-in (default false).",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = ContextTools.Property("string", BoardPropDescription),
            ["route"] = ContextTools.Property("string", "Optional route substring filter (e.g. /api/orders)"),
            ["snapshot"] = ContextTools.Property("string", "Optional pinned commit snapshot name"),
        }),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool EvidenceTool { get; } = new()
    {
        Name = Evidence,
        Description = "Read scrubbed Workshop evidence (HTTP flows, local OTel spans, traces, spatial pins) scoped to the caller's board. Refused by default until workshop_agent_read is enabled.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = ContextTools.Property("string", BoardPropDescription),
            ["id"] = ContextTools.Property("string", "Optional specific evidence id scoped to caller's board"),
            ["trace_id"] = ContextTools.Property("string", "Optional W3C trace id filter"),
            ["limit"] = ContextTools.Property("integer", "Maximum evidence items to return (1 to 50, default 20)", minimum: 1),
        }),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool CapsuleTool { get; } = new()
    {
        Name = Capsule,
        Description = "Inspect a frozen Workshop Capsule, its SHA-256 check_digest, and latest 3x base-red to 3x head-green verdict scoped to the caller's board. Requires workshop_agent_read opt-in.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = ContextTools.Property("string", BoardPropDescription),
            ["capsule_id"] = ContextTools.Property("string", "Optional frozen Capsule id scoped to caller's board"),
            ["mission"] = ContextTools.Property("string", "Optional mission id or title"),
        }),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool CompareTool { get; } = new()
    {
        Name = Compare,
        Description = "Compare scrubbed Multiverse observation branches scoped to the caller's board. Requires workshop_agent_read opt-in.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["board"] = ContextTools.Property("string", BoardPropDescription),
            ["run_id"] = ContextTools.Property("string", "Optional Multiverse run id"),
            ["worlds"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Optional world names to compare",
                ["items"] = new JsonObject { ["type"] = "string" },
            },
        }),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool RunTool { get; } = new()
    {
        Name = Run,
        Description = "Trigger a 3x base-red to 3x head-green Workshop Capsule verification run and return a durable op_id for reconciliation. Never auto-merges.",
        InputSchema = ContextTools.Schema(
            new JsonObject
            {
                ["board"] = ContextTools.Property("string", BoardPropDescription),
                ["capsule_id"] = ContextTools.Property("string", "Frozen Capsule id to run"),
                ["base_ref"] = ContextTools.Property("string", "Base git ref or SHA (default base)"),
                ["head_ref"] = ContextTools.Property("string", "Head git ref or SHA (default head)"),
                ["mission"] = ContextTools.Property("string", "Optional mission id or title to attach verdict to"),
                ["stage"] = ContextTools.Property("string", "Optional mission stage tag (e.g. S1)"),
                ["ac_id"] = ContextTools.Property("string", "Optional Capsule-backed acceptance criterion id (e.g. AC-1)"),
                ["op_id"] = ContextTools.Property("string", "Optional caller idempotency key for durable reconciliation"),
            },
            required: ["capsule_id"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool ResultTool { get; } = new()
    {
        Name = Result,
        Description = "Read the reconciled execution state and verdict of a workshop_run operation id (op_id) scoped to the caller's board.",
        InputSchema = ContextTools.Schema(
            new JsonObject
            {
                ["board"] = ContextTools.Property("string", BoardPropDescription),
                ["op_id"] = ContextTools.Property("string", "Durable operation id returned by workshop_run"),
            },
            required: ["op_id"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    /// <summary>The six workshop_* MCP tools.</summary>
    internal static IReadOnlyList<Tool> All { get; } = [MapTool, EvidenceTool, CapsuleTool, CompareTool, RunTool, ResultTool];

    /// <summary>Dispatches one of the six workshop_* MCP tools.</summary>
    /// <param name="tool">Tool name.</param>
    /// <param name="services">Request service provider.</param>
    /// <param name="arguments">Tool call arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(string tool, IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) =>
        tool switch
        {
            Map => CallMap(services, arguments, ct),
            Evidence => CallEvidence(services, arguments, ct),
            Capsule => CallCapsule(services, arguments, ct),
            Compare => CallCompare(services, arguments, ct),
            Run => CallRun(services, arguments, ct),
            _ => CallResult(services, arguments, ct),
        };

    private static async ValueTask<CallToolResult> CallMap(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Map, arguments, "board", "route", "snapshot");
        var board = McpArguments.OptionalString(Map, arguments, "board");
        var route = McpArguments.OptionalString(Map, arguments, "route");
        var snapshot = McpArguments.OptionalString(Map, arguments, "snapshot");
        if ((refused ?? McpArguments.FirstError(McpArguments.Failed(board), McpArguments.Failed(route), McpArguments.Failed(snapshot))) is { } err)
        {
            return McpResults.Failure(services, err);
        }

        var answer = await services.GetRequiredService<WorkshopToolAuth>()
            .ReadMap(ScopeOf(services), board.Value, route.Value, snapshot.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static m => string.Create(CultureInfo.InvariantCulture, $"map {m.BoardKey}: {m.Routes.Count} routes, {m.Snapshots.Count} snapshots"));
    }

    private static async ValueTask<CallToolResult> CallEvidence(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Evidence, arguments, "board", "id", "trace_id", "limit");
        var board = McpArguments.OptionalString(Evidence, arguments, "board");
        var id = McpArguments.OptionalString(Evidence, arguments, "id");
        var trace = McpArguments.OptionalString(Evidence, arguments, "trace_id");
        var limit = McpArguments.OptionalLong(Evidence, arguments, "limit", min: 1, max: WorkshopToolAuth.MaxEvidenceLimit);
        if ((refused ?? McpArguments.FirstError(McpArguments.Failed(board), McpArguments.Failed(id), McpArguments.Failed(trace), McpArguments.Failed(limit))) is { } err)
        {
            return McpResults.Failure(services, err);
        }

        var query = new WorkshopEvidenceQuery(board.Value, id.Value, trace.Value, (int?)limit.Value);
        var answer = await services.GetRequiredService<WorkshopToolAuth>()
            .ReadEvidence(ScopeOf(services), query, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static e => string.Create(CultureInfo.InvariantCulture, $"{e.Items.Count} evidence item(s)"));
    }

    private static async ValueTask<CallToolResult> CallCapsule(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Capsule, arguments, "board", "capsule_id", "mission");
        var board = McpArguments.OptionalString(Capsule, arguments, "board");
        var capsule = McpArguments.OptionalString(Capsule, arguments, "capsule_id");
        var mission = McpArguments.OptionalString(Capsule, arguments, "mission");
        if ((refused ?? McpArguments.FirstError(McpArguments.Failed(board), McpArguments.Failed(capsule), McpArguments.Failed(mission))) is { } err)
        {
            return McpResults.Failure(services, err);
        }

        var answer = await services.GetRequiredService<WorkshopToolAuth>()
            .ReadCapsule(ScopeOf(services), board.Value, capsule.Value, mission.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static c => string.Create(CultureInfo.InvariantCulture, $"{c.Capsules.Count} capsule(s)"));
    }

    private static async ValueTask<CallToolResult> CallCompare(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Compare, arguments, "board", "run_id", "worlds");
        var board = McpArguments.OptionalString(Compare, arguments, "board");
        var run = McpArguments.OptionalString(Compare, arguments, "run_id");
        var worlds = McpArguments.OptionalStringArray(Compare, arguments, "worlds");
        if ((refused ?? McpArguments.FirstError(McpArguments.Failed(board), McpArguments.Failed(run), McpArguments.Failed(worlds))) is { } err)
        {
            return McpResults.Failure(services, err);
        }

        var answer = await services.GetRequiredService<WorkshopToolAuth>()
            .ReadCompare(ScopeOf(services), board.Value, run.Value, worlds.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static c => string.Create(CultureInfo.InvariantCulture, $"{c.Branches.Count} branch(es), {c.DiffCount} diff(s)"));
    }

    private static async ValueTask<CallToolResult> CallRun(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Run, arguments, "board", "capsule_id", "base_ref", "head_ref", "mission", "stage", "ac_id", "op_id");
        var board = McpArguments.OptionalString(Run, arguments, "board");
        var capsule = McpArguments.RequiredString(Run, arguments, "capsule_id", "cap_demo");
        var baseRef = McpArguments.OptionalString(Run, arguments, "base_ref");
        var headRef = McpArguments.OptionalString(Run, arguments, "head_ref");
        var mission = McpArguments.OptionalString(Run, arguments, "mission");
        var stage = McpArguments.OptionalString(Run, arguments, "stage");
        var ac = McpArguments.OptionalString(Run, arguments, "ac_id");
        var op = McpArguments.OptionalString(Run, arguments, "op_id");
        var err = refused ?? McpArguments.FirstError(
            McpArguments.Failed(board), McpArguments.Failed(capsule), McpArguments.Failed(baseRef), McpArguments.Failed(headRef),
            McpArguments.Failed(mission), McpArguments.Failed(stage), McpArguments.Failed(ac), McpArguments.Failed(op));
        if (err is not null)
        {
            return McpResults.Failure(services, err);
        }

        var input = new WorkshopRunInput(board.Value, capsule.Value, baseRef.Value ?? "base", headRef.Value ?? "head", mission.Value, stage.Value, ac.Value, op.Value);
        var answer = await services.GetRequiredService<WorkshopToolAuth>().TriggerRun(ScopeOf(services), input, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static o => $"queued {o.CapsuleKey} ({o.OperationKey}): {o.Status}");
    }

    private static async ValueTask<CallToolResult> CallResult(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Result, arguments, "board", "op_id");
        var board = McpArguments.OptionalString(Result, arguments, "board");
        var op = McpArguments.RequiredString(Result, arguments, "op_id", "op_0123456789abcdef");
        if ((refused ?? McpArguments.FirstError(McpArguments.Failed(board), McpArguments.Failed(op))) is { } err)
        {
            return McpResults.Failure(services, err);
        }

        var answer = await services.GetRequiredService<WorkshopToolAuth>()
            .ReadResult(ScopeOf(services), board.Value, op.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static o => $"{o.OperationKey} ({o.CapsuleKey}): {o.Status}");
    }

    private static WorkshopCallerScope ScopeOf(IServiceProvider services)
    {
        var caller = services.GetService<ICallerContextAccessor>()?.Current;
        var kind = McpEndpointKinds.Of(services) == McpEndpointKind.Mate ? "mate" : caller?.Actor ?? "session";
        return new WorkshopCallerScope(kind, ReadBoardHeader(services), caller?.Repo?.Value, IsConfined: false);
    }

    private static string? ReadBoardHeader(IServiceProvider services)
    {
        var headers = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers;
        if (headers is null || !headers.TryGetValue("X-Sindri-Board", out var raw))
        {
            return null;
        }

        var text = raw.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
