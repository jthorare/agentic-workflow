using System.Text.Json;
using Aw.Context.Core.Trust;
using Aw.Kernel.Json;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The fence around a live Linear project for a session (<see cref="FencePlan.LinearProjectLive"/>).</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class LinearProjectFencing(JsonSerializerOptions json) : ILinearProjectFencing
{
    private static readonly string[] _typed = ["name", "description"];

    public JsonElement Project(LinearProjectWriteView value)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(value, json));
        return McpFencing.Apply(document.RootElement, FencePlan.LinearProjectLive);
    }

    public ChangeLinearProjectBody Opened(ChangeLinearProjectBody body) =>
        body.Opened is { } opened ? body with { Opened = opened.ToDictionary(static f => f.Key, static f => PlainText(f.Value), StringComparer.Ordinal) } : body;

    public LinearFieldConflict[] Fields(IReadOnlyList<LinearFieldConflict> fields) =>
        [.. fields.Select(static f => _typed.Contains(f.Field, StringComparer.Ordinal) ? f with { Opened = FencedText(f.Opened), Linear = FencedText(f.Linear) } : f)];

    private static JsonElement PlainText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && UntrustedFence.Unwrap(FencePlan.LinearProjectLive.Source, value.GetString() ?? string.Empty) is { } text ? LinearChangeFields.Text(text) : value;

    private static JsonElement FencedText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? LinearChangeFields.Text(UntrustedFence.Wrap(FencePlan.LinearProjectLive.Source, author: null, value.GetString() ?? string.Empty)) : value;
}
