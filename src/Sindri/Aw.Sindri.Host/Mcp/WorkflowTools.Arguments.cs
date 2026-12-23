using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

internal static partial class WorkflowTools
{
    /// <summary>A findings refusal carries text from the stored spec, which another agent may have written: fence it like workflow_validate's findings.</summary>
    private static Result<T> FenceFindings<T>(Result<T> answer) =>
        answer.IsError && string.Equals(answer.Error.Code, SindriErrors.GraphFindings.Code, StringComparison.Ordinal)
            ? SindriErrors.GraphFindings.With(UntrustedFence.Wrap("sindri:workflow", author: null, answer.Error.Message))
            : answer;

    private static Result<WorkflowSlug> Slug(string tool, IDictionary<string, JsonElement>? arguments) =>
        McpArguments.RequiredString(tool, arguments, "slug", "morning-check").Bind(WorkflowReadEndpoints.Slug);

    private static Result<int> Base(string tool, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.ContainsKey("baseRevision"))
        {
            return Missing(tool, "baseRevision", "3");
        }

        var value = McpArguments.OptionalLong(tool, arguments, "baseRevision", min: 1, max: int.MaxValue);
        return value.IsError ? value.Error : value.Value is { } n ? (int)n : Missing(tool, "baseRevision", "3");
    }

    /// <summary>An optional JSON object or array argument as JSON text.</summary>
    private static Result<string?> Json(string tool, IDictionary<string, JsonElement>? arguments, string name, JsonValueKind kind)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var raw) || raw.ValueKind == JsonValueKind.Null)
        {
            return (string?)null;
        }

        return raw.ValueKind == kind
            ? raw.GetRawText()
            : ContextErrors.McpArgumentsInvalid.With($"'{name}' must be {(kind == JsonValueKind.Array ? "an array" : "an object")} (fix: see {tool}'s input schema)");
    }

    private static Error Missing(string tool, string name, string example) =>
        ContextErrors.McpArgumentsInvalid.With($"{tool} needs '{name}' (fix: call it with {{\"{name}\": {example}}})");
}
