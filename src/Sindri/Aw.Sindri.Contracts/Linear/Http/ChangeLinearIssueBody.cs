using System.Text.Json;

namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>The body of POST /sindri/linear/issues/{key}/change: only the changed fields, under the same names in both. A part left out is empty.</summary>
/// <param name="Opened">The values the sheet opened with.</param>
/// <param name="Set">The new values (null clears assigneeId, projectId, cycleId and parentKey).</param>
public sealed record ChangeLinearIssueBody(IReadOnlyDictionary<string, JsonElement>? Opened = null, IReadOnlyDictionary<string, JsonElement>? Set = null);
