using System.Text.Json;

namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>The body of POST /sindri/linear/projects/{project}/change: only the changed fields, under the same names in both. A part left out is empty.</summary>
/// <param name="Opened">The values a form opened with; a field left out is not compared with Linear's.</param>
/// <param name="Set">The new values (null clears the description, the lead and either date).</param>
/// <param name="OpenedSha256">The opened name and description as the hashes a session's live read gave.</param>
public sealed record ChangeLinearProjectBody(
    IReadOnlyDictionary<string, JsonElement>? Opened = null,
    IReadOnlyDictionary<string, JsonElement>? Set = null,
    IReadOnlyDictionary<string, string>? OpenedSha256 = null);
