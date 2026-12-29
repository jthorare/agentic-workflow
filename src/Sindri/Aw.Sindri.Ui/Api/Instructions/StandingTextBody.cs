using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Api.Instructions;

/// <summary>The body of POST /sindri/instructions.</summary>
/// <param name="Text">The new text; empty takes it away.</param>
/// <param name="Board">The board whose text it is, or null for the text every agent gets.</param>
/// <param name="BaseVersion">The version of the text this one was made from; left out when the read gave none.</param>
internal sealed record StandingTextBody(string Text, string? Board = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BaseVersion = null);
