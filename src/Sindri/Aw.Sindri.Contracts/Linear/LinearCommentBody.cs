using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Linear;

/// <summary>The body of POST /sindri/linear/issues/{key}/comments.</summary>
/// <param name="ClientId">The app's uuid, made at the box's first character; a retry sends the same one.</param>
/// <param name="Body">The text, 1 to 65536 characters.</param>
/// <param name="ParentId">The Linear id of the comment answered, for a reply; left out for a top-level comment.</param>
public sealed record LinearCommentBody(
    string ClientId,
    string Body,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ParentId = null);
