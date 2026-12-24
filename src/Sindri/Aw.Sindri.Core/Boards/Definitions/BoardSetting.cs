using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>A setting of a shared board: a value that differs per computer.</summary>
/// <param name="Type">One of <see cref="BoardSettingType.All"/>.</param>
/// <param name="Required">Whether the board can't be applied without it.</param>
/// <param name="Default">The value when none is given.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardSetting(
    string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Required = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonNode? Default = null);
