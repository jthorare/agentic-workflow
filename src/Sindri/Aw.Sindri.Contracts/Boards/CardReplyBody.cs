using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/cards/{card}/reply. Accepts names the outcomes this caller knows beyond the first ones; without it a reply never waits.</summary>
public sealed record CardReplyBody(
    string ReplyId,
    string Text,
    long ExpectedVersion,
    string ExpectedTarget,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Accepts = null);
