using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    /// <summary>board_bindings_list's name.</summary>
    internal const string BindingsList = "board_bindings_list";

    /// <summary>board_binding_save's name.</summary>
    internal const string BindingSave = "board_binding_save";

    /// <summary>board_binding_set_state's name.</summary>
    internal const string BindingSetState = "board_binding_set_state";

    /// <summary>board_settings_update's name.</summary>
    internal const string SettingsUpdate = "board_settings_update";

    /// <summary>board_archive's name.</summary>
    internal const string Archive = "board_archive";

    private static readonly string[] _bindingSaveNames =
    [
        "board", "column", "event", "workflow", "actionName", "outcomeDestination", "id",
        "hasIssue", "hasPr", "issueKeyPrefix", "sourceKind", "titleContains",
        "skills", "workflows", "workflowOrder", "outcomeRoutes", "maxAutoEntries",
        "memoryNames", "memoryLimit", "clearMemoryNames",
    ];

    private static async ValueTask<CallToolResult> CallBindingsList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(BindingsList, arguments, ["board", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var board = McpArguments.RequiredString(BindingsList, arguments, "board", "brd_0123456789abcdef");
        if ((McpArguments.Failed(page) ?? McpArguments.Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<ListBoardBindingsRequest, ListBoardBindingsResponse>>()
            .Handle(new ListBoardBindingsRequest(board.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Value}: autoMove={(r.AutoMove ? "on" : "off")}, {r.Bindings.Count} binding(s)"), FencePlan.BoardBindings, page.Value);
    }

    private static async ValueTask<CallToolResult> CallBindingSave(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = ReadSaveBinding(arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var saved = await services.GetRequiredService<IService<SaveBoardBindingRequest, BoardBindingResponse>>()
            .Handle(request.Value, ct).ConfigureAwait(false);
        if (saved.IsSuccess)
        {
            _ = await CatchUp(services, saved.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, saved, static r => string.Create(CultureInfo.InvariantCulture, $"saved binding {r.Binding.Id.Value}: {r.Binding.Column} ({r.Binding.Event}) -> {r.Binding.Workflow?.Value}@{r.Binding.WorkflowRevision} (r{r.Binding.Revision})"), FencePlan.BoardBinding);
    }

    private static Result<SaveBoardBindingRequest> ReadSaveBinding(IDictionary<string, JsonElement>? arguments)
    {
        var refused = McpArguments.Only(BindingSave, arguments, _bindingSaveNames);
        var board = McpArguments.RequiredString(BindingSave, arguments, "board", "brd_0123456789abcdef");
        var column = McpArguments.RequiredString(BindingSave, arguments, "column", "In Progress");
        var ev = McpArguments.RequiredString(BindingSave, arguments, "event", "enter");
        var skills = ReadColumnSkills(arguments);
        var offered = ReadOffered(arguments);
        var memory = ReadMemorySettings(arguments);
        // why: a column's own rule (skills, workflows or memories) may leave the workflow out; any other rule is a workflow's
        var workflow = IsColumnRuleCall(arguments)
            ? McpArguments.OptionalString(BindingSave, arguments, "workflow")
            : McpArguments.RequiredString(BindingSave, arguments, "workflow", "bug-to-pr").Map(static w => (string?)w);
        var actionName = McpArguments.OptionalString(BindingSave, arguments, "actionName");
        var outcome = McpArguments.OptionalString(BindingSave, arguments, "outcomeDestination");
        var id = McpArguments.OptionalString(BindingSave, arguments, "id");
        var routes = ReadOutcomeRoutes(arguments);
        var limit = McpArguments.OptionalLong(BindingSave, arguments, "maxAutoEntries", min: 1, max: BoardAutoChain.MostEntries);
        var filter = ReadBindingFilter(arguments);
        var order = ReadWorkflowOrder(arguments);
        var error = McpArguments.FirstError(
            refused, McpArguments.Failed(order),
            McpArguments.Failed(board), McpArguments.Failed(column), McpArguments.Failed(ev), McpArguments.Failed(workflow),
            McpArguments.Failed(actionName), McpArguments.Failed(outcome), McpArguments.Failed(id), McpArguments.Failed(filter),
            McpArguments.Failed(skills), McpArguments.Failed(offered), McpArguments.Failed(routes), McpArguments.Failed(limit),
            McpArguments.Failed(memory));
        if (error is not null)
        {
            return error;
        }

        return new SaveBoardBindingRequest(
            board.Value, column.Value, ev.Value, workflow.Value, actionName.Value, filter.Value,
            InputMap: null, outcome.Value, id.Value, skills.Value, (int?)limit.Value, routes.Value)
        {
            Workflows = offered.Value,
            MemoryNames = memory.Value.Names,
            MemoryLimit = memory.Value.Limit,
            ClearMemoryNames = memory.Value.Clear,
            WorkflowOrder = order.Value,
        };
    }

    private static bool IsColumnRuleCall(IDictionary<string, JsonElement>? arguments) =>
        arguments is not null
        && (arguments.ContainsKey("skills") || arguments.ContainsKey("workflows") || arguments.ContainsKey("workflowOrder")
            || (arguments.TryGetValue("workflow", out var workflow) && workflow.ValueKind == JsonValueKind.String
                && string.IsNullOrWhiteSpace(workflow.GetString()))
            || arguments.ContainsKey("memoryNames") || arguments.ContainsKey("memoryLimit") || arguments.ContainsKey("clearMemoryNames"));

    private static Result<EnterWorkflowOrder?> ReadWorkflowOrder(IDictionary<string, JsonElement>? arguments)
    {
        var word = McpArguments.OptionalString(BindingSave, arguments, "workflowOrder");
        if (word.IsError || word.Value is null)
        {
            return word.IsError ? word.Error : Kernel.Results.Success<EnterWorkflowOrder?>(value: null);
        }

        return string.Equals(word.Value, BeforeSkills, StringComparison.Ordinal)
            ? EnterWorkflowOrder.BeforeSkills
            : ContextErrors.McpArgumentsInvalid.With($"{BindingSave} needs 'workflowOrder' to be '{BeforeSkills}'");
    }

    private static Result<BoardBindingFilter?> ReadBindingFilter(IDictionary<string, JsonElement>? arguments)
    {
        var hasIssue = McpArguments.OptionalBool(BindingSave, arguments, "hasIssue");
        var hasPr = McpArguments.OptionalBool(BindingSave, arguments, "hasPr");
        var issueKeyPrefix = McpArguments.OptionalString(BindingSave, arguments, "issueKeyPrefix");
        var sourceKind = McpArguments.OptionalString(BindingSave, arguments, "sourceKind");
        var titleContains = McpArguments.OptionalString(BindingSave, arguments, "titleContains");
        if (McpArguments.FirstError(McpArguments.Failed(hasIssue), McpArguments.Failed(hasPr), McpArguments.Failed(issueKeyPrefix), McpArguments.Failed(sourceKind), McpArguments.Failed(titleContains)) is { } error)
        {
            return error;
        }

        return hasIssue.Value is null && hasPr.Value is null && issueKeyPrefix.Value is null && sourceKind.Value is null && titleContains.Value is null
            ? Kernel.Results.Success<BoardBindingFilter?>(value: null)
            : new BoardBindingFilter(hasIssue.Value, hasPr.Value, issueKeyPrefix.Value, sourceKind.Value, titleContains.Value);
    }

    private static async ValueTask<CallToolResult> CallBindingSetState(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(BindingSetState, arguments, "board", "binding", "paused", "disabled");
        var board = McpArguments.RequiredString(BindingSetState, arguments, "board", "brd_0123456789abcdef");
        var binding = McpArguments.RequiredString(BindingSetState, arguments, "binding", "bnd_0123456789abcdef");
        var paused = McpArguments.OptionalBool(BindingSetState, arguments, "paused");
        var disabled = McpArguments.OptionalBool(BindingSetState, arguments, "disabled");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(binding), McpArguments.Failed(paused), McpArguments.Failed(disabled)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var updated = await services.GetRequiredService<IService<SetBoardBindingStateRequest, BoardBindingResponse>>()
            .Handle(new SetBoardBindingStateRequest(board.Value, binding.Value, paused.Value ?? false, disabled.Value ?? false), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"binding {r.Binding.Id.Value}: paused={(r.Binding.Paused ? "true" : "false")}, disabled={(r.Binding.Disabled ? "true" : "false")} (r{r.Binding.Revision})"), FencePlan.BoardBinding);
    }

    private static async ValueTask<CallToolResult> CallSettingsUpdate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(SettingsUpdate, arguments, "board", "autoMove", "maxConcurrentAgents");
        var board = McpArguments.RequiredString(SettingsUpdate, arguments, "board", "brd_0123456789abcdef");
        var autoMove = McpArguments.OptionalBool(SettingsUpdate, arguments, "autoMove");
        var limit = McpArguments.OptionalLong(SettingsUpdate, arguments, "maxConcurrentAgents", min: 0, max: int.MaxValue);
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(autoMove), McpArguments.Failed(limit)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        if (autoMove.Value is null && limit.Value is null)
        {
            return McpResults.Failure(services, ContextErrors.McpArgumentsInvalid.With($"{SettingsUpdate} needs 'autoMove' (true or false) or 'maxConcurrentAgents' (0 for no limit) (fix: call with {{\"board\": \"{board.Value}\", \"autoMove\": true}})"));
        }

        var updated = await services.GetRequiredService<IService<SetBoardSettingsRequest, BoardSettingsResponse>>()
            .Handle(new SetBoardSettingsRequest(board.Value, autoMove.Value, (int?)limit.Value), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"{r.Line()} (seq {r.Sequence})"), FencePlan.BoardCreated);
    }

    private static async ValueTask<CallToolResult> CallArchive(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Archive, arguments, "board", "archived");
        var board = McpArguments.RequiredString(Archive, arguments, "board", "brd_0123456789abcdef");
        var archived = McpArguments.OptionalBool(Archive, arguments, "archived");
        if (McpArguments.FirstError(refused, McpArguments.Failed(board), McpArguments.Failed(archived)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var flag = archived.Value ?? true;
        var updated = await services.GetRequiredService<IService<ArchiveBoardRequest, ArchiveBoardResponse>>()
            .Handle(new ArchiveBoardRequest(board.Value, flag), ct).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            _ = await CatchUp(services, updated.Value.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, updated, static r => string.Create(CultureInfo.InvariantCulture, $"board {r.Board.Id.Value} {(r.Board.Archived ? "archived" : "restored")} (seq {r.Sequence})"), FencePlan.BoardCreated);
    }
}
