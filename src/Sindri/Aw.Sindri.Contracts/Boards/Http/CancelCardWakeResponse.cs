using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A message taken back.</summary>
/// <param name="Request">The wake's request id.</param>
/// <param name="Card">The card.</param>
/// <param name="Outcome">'cancelled'.</param>
public sealed record CancelCardWakeResponse([property: JsonPropertyName("requestId")] string Request, BoardCardId Card, string Outcome)
{
    public string? Text { get; init; }
}
