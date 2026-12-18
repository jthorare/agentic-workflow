using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Home;

/// <summary>One source of Home rows and whether it could be read (issue 5250): what tells "nothing needs you" from "I could not look".</summary>
/// <param name="Name">The source's name ('workflow-questions', 'aw-meta').</param>
/// <param name="State">Ok, stale, unavailable or not set up.</param>
/// <param name="LastGoodRead">When it was last read whole, or null when it never was since Sindri started.</param>
/// <param name="Reason">Why it is stale or unavailable, or what is not set up, in one line; null when ok.</param>
public sealed record HomeSourceHealth(string Name, HomeSourceState State, DateTimeOffset? LastGoodRead, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null);
