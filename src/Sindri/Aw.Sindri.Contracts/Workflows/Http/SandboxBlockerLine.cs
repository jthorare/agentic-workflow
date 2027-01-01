using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>A blocker in the owner's words: what Check again, <c lang="text">sindri sandbox check</c> and <c lang="text">sindri doctor</c> print (sandbox spec §8).</summary>
/// <param name="Code">The SND-LAUNCH code.</param>
/// <param name="Reason">The code's reason.</param>
/// <param name="Source">The credential source for -017; null otherwise.</param>
/// <param name="Text">The sentence.</param>
/// <param name="Command">The copyable second line, or null.</param>
/// <param name="State">'gray' or 'wait' when the card is never red; null otherwise.</param>
/// <param name="Detail">What the check observed (the failing path or line), omitted from the JSON when there is none.</param>
public sealed record SandboxBlockerLine(
    string Code,
    string Reason,
    string? Source,
    string Text,
    string? Command,
    string? State,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Detail = null)
{
    /// <inheritdoc />
    public override string ToString() => "SandboxBlockerLine(hidden)";

    /// <summary>Whether this line describes a note instead of a blocker.</summary>
    [JsonIgnore]
    public bool Quiet => string.Equals(State, "gray", StringComparison.Ordinal) || string.Equals(State, "wait", StringComparison.Ordinal);
}
