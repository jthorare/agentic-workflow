using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/agents/wake. The same request again gives the first answer again, so every field of a retry is the one sent first. Without a seat number none is written.</summary>
public sealed record CardWakeBody(
    string RequestId,
    string Card,
    string Text,
    string Source,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ExpectSeat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Repo = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Provider = null);
