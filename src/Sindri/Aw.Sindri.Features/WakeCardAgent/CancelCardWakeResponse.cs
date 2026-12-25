using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>A message taken back.</summary>
/// <param name="Request">The wake's request id.</param>
/// <param name="Card">The card.</param>
/// <param name="Outcome">'cancelled'.</param>
public sealed record CancelCardWakeResponse([property: JsonPropertyName("requestId")] string Request, BoardCardId Card, string Outcome)
{
    /// <summary>The whole message as it was stored (redacted), so that it can be typed again. Untrusted text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; init; }
}
