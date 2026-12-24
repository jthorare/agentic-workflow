using System.Text.Json;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>Maps one polled Linear event into an immutable-ID <see cref="OnCallIntakeCandidate"/> (#5249).</summary>
internal static class OnCallIntakeCandidateMapper
{
    internal static OnCallIntakeCandidate From(PolledEvent polled) =>
        new(
            polled.DeliveryKey,
            polled.Kind.Key,
            Field(polled, "issueId"),
            Field(polled, "identifier"),
            Field(polled, "teamId"),
            Field(polled, "teamKey"),
            Field(polled, "title"),
            OptionalField(polled, "description"),
            Field(polled, "url"),
            OptionalField(polled, "currentAssigneeId"),
            OptionalField(polled, "toAssigneeId"),
            OptionalField(polled, "labelId"),
            OptionalField(polled, "stateId"),
            OptionalField(polled, "stateType"),
            ParseLabels(OptionalField(polled, "labelIds")),
            polled.OccurredAt);

    private static string Field(PolledEvent polled, string name) => OptionalField(polled, name) ?? string.Empty;

    private static string? OptionalField(PolledEvent polled, string name) =>
        polled.Fields.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static IReadOnlyList<string> ParseLabels(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Array
                ? [.. doc.RootElement.EnumerateArray().Select(static e => e.GetString()).OfType<string>()]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
