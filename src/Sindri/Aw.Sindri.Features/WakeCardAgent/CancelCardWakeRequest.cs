using System.Text.Json.Serialization;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Takes back a message that still waits (POST /sindri/agents/wake/cancel); the owner's and the paired phone's.</summary>
/// <param name="Request">The wake's request id.</param>
public sealed record CancelCardWakeRequest([property: JsonPropertyName("requestId")] string Request) : ICommand<CancelCardWakeResponse>;
