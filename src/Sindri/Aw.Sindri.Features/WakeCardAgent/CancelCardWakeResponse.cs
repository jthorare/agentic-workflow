using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>A message taken back.</summary>
/// <param name="Request">The wake's request id.</param>
/// <param name="Card">The card.</param>
/// <param name="Outcome">'cancelled'.</param>
public sealed record CancelCardWakeResponse([property: JsonPropertyName("requestId")] string Request, BoardCardId Card, string Outcome);
