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

    public ChangeLinearProjectBody? Unfenced(ChangeLinearProjectBody body)
    {
        var opened = body.Opened?.ToDictionary(static f => f.Key, static f => PlainText(f.Value), StringComparer.Ordinal);
        var set = body.Set?.ToDictionary(static f => f.Key, static f => PlainText(f.Value), StringComparer.Ordinal);
        return set?.Values.Any(static v => v.ValueKind == JsonValueKind.String && Marked(v.GetString())) == true ? null : body with { Opened = opened, Set = set };
    }

    public CreateLinearProjectRequest? Unfenced(CreateLinearProjectRequest request)
    {
        var plain = request with { Name = Inside(request.Name), Description = request.Description is { } text ? Inside(text) : null };
        return Marked(plain.Name) || Marked(plain.Description) ? null : plain;
    }

    public LinearFieldConflict[] Fields(IReadOnlyList<LinearFieldConflict> fields) =>
        [.. fields.Select(static f => _typed.Contains(f.Field, StringComparer.Ordinal) ? f with { Opened = FencedText(f.Opened), Linear = FencedText(f.Linear) } : f)];

    // why: a body with no name reaches the service's own refusal, not an exception here
    private static string Inside(string text) => string.IsNullOrEmpty(text) ? text : UntrustedFence.Unwrap(FencePlan.LinearProjectLive.Source, text) ?? text;

    // why: what is left after unfencing: a fence with words around it, or another source's
    private static bool Marked(string? text) => text?.Contains("<untrusted source=", StringComparison.Ordinal) == true;

    private static JsonElement PlainText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && UntrustedFence.Unwrap(FencePlan.LinearProjectLive.Source, value.GetString() ?? string.Empty) is { } text ? LinearChangeFields.Text(text) : value;

    private static JsonElement FencedText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? LinearChangeFields.Text(UntrustedFence.Wrap(FencePlan.LinearProjectLive.Source, author: null, value.GetString() ?? string.Empty)) : value;
}
