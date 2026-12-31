using System.Text.Json;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Which shared board a board was set up from, and with what (seam C of the work team). Saved on this computer only.</summary>
/// <param name="Definition">The shared board's id, for example 'idea-to-shipped'.</param>
/// <param name="Version">The version of its folder.</param>
/// <param name="Hash">The hash of what was applied.</param>
/// <param name="Settings">Each setting by its name, such as 'repo' or 'agents.build'. They hold names of this computer, so an answer to an agent fences them.</param>
public sealed record BoardSetup(string Definition, int Version, string Hash, IReadOnlyDictionary<string, JsonElement> Settings);
